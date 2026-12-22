// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // ================================================================== Side by side: Wi-Fi vs cable, or two PCs
    // The same game servers, the same number of probes (30 each, one a second per server), saved under a name you choose.
    // Switch to the cable (or run it on the other PC) and run again with another name - every saved run is shown side by side.
    // A run from another PC comes over as one line you copy there and paste here. Up to 4 runs per game, in game-compare.txt.
    static class GameCompare
    {
        public sealed class RunRow { public string Server; public double Avg, P95, Jit, Loss; public int N; }   /* round 6 H6-L8: N - probes the row rests on (0 = an older run, not known) */
        public sealed class Saved { public string Game, Name; public DateTime T; public List<RunRow> Rows = new List<RunRow>(); }
        public const int Samples = 30, MaxRuns = 4;
        static string FilePath { get { return Path.Combine(Program.DataDir, "game-compare.txt"); } }
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        static string F(double v) { return double.IsNaN(v) ? "-" : Math.Round(v).ToString(CultureInfo.InvariantCulture); }

        // one line per run:  run|game|name|yyyyMMddHHmm|server=avg/p95/jit/loss;server=...
        public static string Line(Saved s)
        {
            return "run|" + s.Game + "|" + Clean(s.Name) + "|" + s.T.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture) + "|" +
                string.Join(";", s.Rows.Select(r => Clean(r.Server).Replace("=", "-").Replace(";", ",") + "=" + string.Join("/", new[] { r.Avg, r.P95, r.Jit, r.Loss, r.N }.Select(x => double.IsNaN(x) ? "" : x.ToString("0.#", CultureInfo.InvariantCulture)))));
        }
        static string RowsOf(Saved s) { var l = Line(s); return l.Substring(l.LastIndexOf('|') + 1); }
        public static Saved ParseLine(string l)
        {
            var p = (l ?? "").Trim().Split('|'); if (p.Length != 5 || p[0] != "run" || !Regex.IsMatch(p[1], "^[a-z0-9-]{1,40}$")) return null;
            DateTime t; if (!DateTime.TryParseExact(p[3], "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return null;
            var s = new Saved { Game = p[1], Name = Clean(p[2]), T = t };
            foreach (var part in p[4].Split(';').Take(12))
            {
                int eq = part.IndexOf('='); if (eq <= 0) continue; var n = part.Substring(eq + 1).Split('/'); if (n.Length != 4 && n.Length != 5) continue;
                Func<string, double> d = x => { double v; return double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0 && v < 100000 ? v : double.NaN; };
                s.Rows.Add(new RunRow { Server = Clean(part.Substring(0, eq)), Avg = d(n[0]), P95 = d(n[1]), Jit = d(n[2]), Loss = d(n[3]), N = n.Length > 4 && !double.IsNaN(d(n[4])) ? (int)d(n[4]) : 0 });
            }
            return s.Rows.Count == 0 ? null : s;
        }
        static string Clean(string s) { s = new string((s ?? "").Where(c => !char.IsControl(c) && c != '|').ToArray()).Trim(); return s.Length > 40 ? s.Substring(0, 40) : s; }
        static List<Saved> Load() { try { return File.Exists(FilePath) ? File.ReadLines(FilePath).Take(200)   /* L-91: never more than 200 lines read */.Select(ParseLine).Where(x => x != null).ToList() : new List<Saved>(); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return null; } }   /* T114-3: null = couldn't read (never written over) */
        static void Store(List<Saved> all) { try { SafeFile.WriteText(FilePath, string.Join("\r\n", all.Select(Line)) + "\r\n"); }   /* L-92: temp file, then replace */ catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("game compare: " + e.Message); } }

        // input: game | a name for this run - or paste a run copied from another PC | "clear" to start over
        public static List<string[]> Run(Monitor m, string gameIn, string name, string clear, Toolkit.Run run)
        {
            var rows = new List<string[]>(); string q = (gameIn ?? "").Trim();
            var game = Games.All.FirstOrDefault(z => !z.Soon && (string.Equals(z.Id, q, StringComparison.OrdinalIgnoreCase) || string.Equals(z.Name, q, StringComparison.OrdinalIgnoreCase)))
                       ?? (q == "" ? Games.All.FirstOrDefault(z => z.Id == GamePing.Me.Playing) ?? Games.All.FirstOrDefault(z => Games.Monitored().Contains(z.Id)) : null);
            if (game == null) { rows.Add(R(2, "Game", "type a game you added - e.g. valorant", "", "u")); return rows; }
            var all = Load();
            if (all == null) { rows.Add(R(2, "Saved runs", "couldn't read the file of saved runs - nothing was changed; try again in a moment", "", "u")); return rows; }   /* 19 Dec (T114-3) */
            if (string.Equals((clear ?? "").Trim(), "clear", StringComparison.OrdinalIgnoreCase)) { all.RemoveAll(z => z.Game == game.Id); Store(all); rows.Add(R(0, "Cleared", "the saved runs for " + game.Name, "", "u")); return rows; }
            string nm = (name ?? "").Trim();
            var pasted = ParseLine(nm);
            if (pasted != null)
            {
                if (pasted.Game != game.Id) { rows.Add(R(2, "Pasted run", "it's for " + pasted.Game + ", not " + game.Id, "", "u")); return rows; }
                // bug-hunt L-93: the same run pasted again isn't added twice
                if (all.Any(z => z.Game == pasted.Game && z.T == pasted.T && RowsOf(z) == RowsOf(pasted))) { rows.Add(R(3, "Pasted run", "already here - not added again", "", "u")); }
                else { pasted.Name = Clean(pasted.Name + " (other PC)"); all.Add(pasted); }
            }
            else
            {
                if (!Games.Monitored().Contains(game.Id)) { rows.Add(R(2, game.Name, "click it in the Gamer Zone first - that's your OK to contact its servers", "", "u")); return rows; }
                if (nm == "") { string ak; lock (m.L) ak = m.AdapterKind; nm = ak == "Wi-Fi" ? "Wi-Fi" : ak == "LAN" ? "Cable" : ak == "" ? "Run" : ak; }   /* bug-hunt L-94: "Cable" only for a cable */
                var distinct = game.Servers.GroupBy(z => z.Name).Select(gr => gr.First()).ToList();
                if (distinct.Count == 0) { rows.Add(R(2, game.Name, "no servers to compare - add one in the Gamer Zone first", "", "u")); return rows; }
                if (distinct.Count > 8) rows.Add(R(3, "Regions left out", string.Join(", ", distinct.Skip(8).Select(z => z.Name)), "Eight regions fit in one 30-second run - these weren't measured.", "i"));
                var servers = distinct.Take(8).ToList(); /* two servers with the same (cut) name: measured once, never a crash */ var s = new Saved { Game = game.Id, Name = Clean(nm), T = DateTime.Now };
                var samples = servers.ToDictionary(z => z.Name, z => new List<double>());
                var whole = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < Samples && !run.Stop && whole.Elapsed.TotalSeconds < 45; i++)   /* bug-hunt ML-53: slow servers can't stretch the 30-second run past 45 s */
                {
                    var t0 = DateTime.UtcNow; run.Status = string.Format(L.T("Probe {0} of {1} to {2} servers ({3})..."), (i + 1), Samples, servers.Count, nm);
                    foreach (var sv in servers) { string used; double pv = GamePing.Probe(sv, out used); if (double.IsNaN(pv) && !string.IsNullOrEmpty(GamePing.ProbeWhy)) continue;   /* 21 Dec: a name that did not resolve is not a lost packet */ samples[sv.Name].Add(pv); }
                    int wait = 1000 - (int)(DateTime.UtcNow - t0).TotalMilliseconds; if (wait > 0) Thread.Sleep(wait);
                }
                if (run.Stop) { rows.Add(R(1, "Stopped", "the run wasn't saved", "", "m")); return rows; }
                foreach (var sv in servers) { var v = samples[sv.Name].ToArray(); s.Rows.Add(new RunRow { Server = sv.Name, Avg = GameStat.Avg(v), P95 = GameStat.Pct(v, 0.95), Jit = GameStat.Jitter(v), Loss = GameStat.Loss(v), N = v.Length }); }
                all.Add(s);
            }
            var mine = all.Where(z => z.Game == game.Id).OrderBy(z => z.T).ToList();   /* 19 Dec (T66-2): by when each run was made - a pasted older run isn't "the latest" */
            if (mine.Count > MaxRuns) { foreach (var old in mine.Take(mine.Count - MaxRuns)) all.Remove(old); mine = mine.Skip(mine.Count - MaxRuns).ToList(); }
            Store(all);
            // side by side: one row per server, each run's avg / 95% / jitter / loss
            rows.Add(R(-1, game.Name.ToUpperInvariant() + " · SIDE BY SIDE", string.Join("  vs  ", mine.Select(z => z.Name + " (" + z.T.ToString(AdeeboMeter.Draw.Loc("d MMM HH:mm"), CultureInfo.CurrentCulture) + (z.Rows.Any(r => r.N > 0) ? " · " + z.Rows.Where(r => r.N > 0).Min(r => r.N) + " probes" : "") + ")")), "", "m"));
            foreach (var srv in mine.SelectMany(z => z.Rows.Select(r => r.Server)).Distinct())
            {
                var cells = mine.Select(z => { var r = z.Rows.FirstOrDefault(x => x.Server == srv); return z.Name + ": " + (r == null ? "-" : F(r.Avg) + " ms · 95% " + F(r.P95) + " · jitter " + F(r.Jit) + " · loss " + (double.IsNaN(r.Loss) ? "-" : r.Loss.ToString("0.#", CultureInfo.InvariantCulture) + "%")); });
                rows.Add(R(3, srv, string.Join("   |   ", cells), "", "m"));
            }
            if (mine.Count >= 2) rows.Add(R(0, "What it means", Verdict(mine[mine.Count - 2], mine[mine.Count - 1]), "", "i"));
            else rows.Add(R(3, "Next", "now switch (plug in the cable, or go to the other PC) and run again with another name", "", "u"));
            var last = mine.Last();
            rows.Add(new[] { "3", "Copy this run", "to compare with another PC: copy here, paste in that PC's \"name\" box", "", "u", "copy:" + Line(last) });
            return rows;
        }
        // compares the two newest runs on what a gamer feels: jitter and loss first, then the average
        public static string Verdict(Saved a, Saved b)
        {
            var both = new HashSet<string>(a.Rows.Select(r => r.Server).Intersect(b.Rows.Select(r => r.Server)));   /* like with like: only the servers both runs measured */
            bool sameSet = both.Count == a.Rows.Count && both.Count == b.Rows.Count; if (both.Count == 0) return "These runs measured different servers - nothing to compare.";
            Func<Saved, Func<RunRow, double>, double> mean = (s, f) => { var v = s.Rows.Where(r => both.Contains(r.Server)).Select(f).Where(x => !double.IsNaN(x)).ToList(); return v.Count == 0 ? double.NaN : v.Average(); };
            double ja = mean(a, r => r.Jit), jb = mean(b, r => r.Jit), la = mean(a, r => r.Loss), lb = mean(b, r => r.Loss), aa = mean(a, r => r.Avg), ab = mean(b, r => r.Avg);
            var bits = new List<string>();
            if (!double.IsNaN(la) && !double.IsNaN(lb) && Math.Abs(la - lb) >= 0.5) bits.Add((la < lb ? a.Name : b.Name) + " loses fewer packets (" + Math.Min(la, lb).ToString("0.#", CultureInfo.InvariantCulture) + "% vs " + Math.Max(la, lb).ToString("0.#", CultureInfo.InvariantCulture) + "%)");
            if (!double.IsNaN(ja) && !double.IsNaN(jb) && Math.Abs(ja - jb) >= 3) bits.Add((ja < jb ? a.Name : b.Name) + " is steadier (jitter " + F(Math.Min(ja, jb)) + " vs " + F(Math.Max(ja, jb)) + " ms)");
            if (!double.IsNaN(aa) && !double.IsNaN(ab) && Math.Abs(aa - ab) >= 3) bits.Add((aa < ab ? a.Name : b.Name) + " is " + F(Math.Abs(aa - ab)) + " ms quicker on average");
            if (double.IsNaN(aa) && double.IsNaN(ab) && double.IsNaN(la) && double.IsNaN(lb)) return "Neither run got an answer from these servers - nothing to compare.";   /* bug-hunt ML-54 */
            // a run cut short by slow servers (45 s cap) rests on a few probes: its numbers are noise, and the verdict says so
            int na = a.Rows.Where(r => both.Contains(r.Server) && r.N > 0).Select(r => r.N).DefaultIfEmpty(Samples).Min(), nb = b.Rows.Where(r => both.Contains(r.Server) && r.N > 0).Select(r => r.N).DefaultIfEmpty(Samples).Min();
            if (Math.Min(na, nb) < 10) return "Too few probes to compare fairly (" + (na < nb ? a.Name : b.Name) + " got only " + Math.Min(na, nb) + " of " + Samples + " - some servers answered slowly). Run it again.";
            return (bits.Count == 0 ? "No real difference between " + a.Name + " and " + b.Name + " in these runs." : string.Join("; ", bits) + ".") + (sameSet ? "" : " (Compared on the " + both.Count + " servers both runs measured.)");
        }
    }
}
