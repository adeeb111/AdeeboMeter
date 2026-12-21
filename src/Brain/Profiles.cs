// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 20 Dec (Adeeb: "if someone changes ram/hard drive, battery ... should we say it's bad" - then "finish implementing all"):
    //   Parts       - which battery, disks and memory this PC has, by their serial; a swap is a change ("Battery replaced"), and from
    //                 then on that part's trend and its "seen before" count only the new one. Battery wear and disk health are
    //                 followed a year per part: wear rising fast is worth a look, a disk no longer healthy is major (hardware)
    //   NetProfile  - each network's place in your week (home: nights; office: weekday hours; public: now and then) and its own
    //                 normal by hour of the day - the network fingerprint
    //   Passport    - one line a day per network: minutes measured, router and internet times (middle and the slow 5%), loss,
    //                 problem minutes - a year of the line's quality, measured on this PC (the ISP report's record)
    //   AppHistory  - the busiest programs each hour (CPU, memory), a year - "what was slow last Tuesday afternoon"
    //   IncNotes    - an assistant (or you, in the Terminal) leaves a note on an incident; the next one reads it (handover)
    // All of it in the data folder's "ledger" folder, never sent anywhere; Clear in History empties it.
    static class Parts
    {
        public sealed class P { public string Kind = "", Id = "", Name = "", Since = ""; public double Wear = double.NaN; public string Health = ""; }
        internal static bool Testing;
        static string Today { get { return DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); } }
        // what this PC has now (WMI, no admin): batteries by serial, disks by serial with Windows' health, memory as one set
        public static List<P> Read()
        {
            var l = new List<P>();
            try
            {
                double design = double.NaN, full = double.NaN; string bid = "", bname = "";
                HwSpecs.Wmi(@"\\.\root\wmi", "SELECT SerialNumber, ManufactureName, DeviceName, DesignedCapacity FROM BatteryStaticData", o => { bid = (HwSpecs.S(o["SerialNumber"]).Trim() + "|" + HwSpecs.S(o["DesignedCapacity"]).Trim()).Trim('|'); bname = (HwSpecs.S(o["ManufactureName"]).Trim() + " " + HwSpecs.S(o["DeviceName"]).Trim()).Trim(); design = HwSpecs.D(o["DesignedCapacity"]); });
                HwSpecs.Wmi(@"\\.\root\wmi", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", o => full = HwSpecs.D(o["FullChargedCapacity"]));
                if (bid != "") l.Add(new P { Kind = "battery", Id = bid, Name = bname != "" ? bname : "Battery", Wear = design > 0 && full > 0 ? Math.Max(0, Math.Round(100 * (1 - full / design))) : double.NaN });
                HwSpecs.Wmi(@"\\.\root\Microsoft\Windows\Storage", "SELECT SerialNumber, FriendlyName, HealthStatus FROM MSFT_PhysicalDisk", o =>
                {
                    string sn = HwSpecs.S(o["SerialNumber"]).Trim(); if (sn == "") return; int hs = (int)HwSpecs.D(o["HealthStatus"]);
                    l.Add(new P { Kind = "disk", Id = sn, Name = HwSpecs.S(o["FriendlyName"]).Trim(), Health = hs == 0 ? "healthy" : hs == 1 ? "warning" : hs == 2 ? "unhealthy" : "unknown" });
                });
                var mods = new List<string>(); double total = 0;
                HwSpecs.Wmi(@"\\.\root\cimv2", "SELECT SerialNumber, Capacity FROM Win32_PhysicalMemory", o => { mods.Add(HwSpecs.S(o["SerialNumber"]).Trim()); total += HwSpecs.D(o["Capacity"]); });
                if (total > 0) l.Add(new P { Kind = "memory", Id = (total / (1L << 30)).ToString("0", CultureInfo.InvariantCulture) + "GB|" + string.Join("+", mods.OrderBy(x => x, StringComparer.Ordinal)), Name = (total / (1L << 30)).ToString("0", CultureInfo.InvariantCulture) + " GB of memory" });
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("parts: " + e.Message); }
            return l;
        }
        // the checks whose daily lines belong to a part: a swap starts them over (no "wear 41% -> 3%" line - "Battery replaced")
        static readonly Dictionary<string, string[]> Checks = new Dictionary<string, string[]> { { "battery", new[] { "battery", "charger" } }, { "disk", new[] { "disk", "drives" } }, { "memory", new[] { "pressure" } } };
        // once a day with the soft run: what changed, what is wearing; returns what it said (the self-test reads it)
        public static List<string> Daily() { return Compare(Read(), Store.Read("parts.txt"), Store.Read("parts-trend.txt", 20000), true); }
        internal static List<string> Compare(List<P> now, List<string[]> was, List<string[]> trend, bool write)
        {
            var said = new List<string>(); if (now.Count == 0) return said;   /* WMI said nothing: no news, never "everything was removed" */
            var keep = new List<string[]>();
            foreach (var kind in new[] { "battery", "disk", "memory" })
            {
                var before = was.Where(r => r.Length >= 4 && r[0] == kind).ToList(); var cur = now.Where(p => p.Kind == kind).ToList();
                if (cur.Count == 0) { keep.AddRange(before); continue; }   /* not read today: kept as it was, never "removed" */
                bool firstLook = before.Count == 0;
                var added = cur.Where(p => !before.Any(r => r[1] == p.Id)).ToList(); var gone = before.Where(r => !cur.Any(p => p.Id == r[1])).ToList();
                foreach (var p in cur) { var b0 = before.FirstOrDefault(r => r[1] == p.Id); p.Since = b0 != null ? b0[3] : Today; keep.Add(new[] { kind, p.Id, p.Name, p.Since }); }
                if (firstLook || added.Count == 0 && gone.Count == 0) continue;
                if (kind == "battery") { said.Add(Say(0, "Battery replaced - its history starts today")); if (write) Restart(kind); }
                else if (kind == "memory") { said.Add(Say(0, "Memory changed - now " + cur[0].Name + "; its history starts today")); if (write) Restart(kind); }
                else
                {
                    for (int i = 0; i < added.Count; i++) said.Add(Say(0, (i < gone.Count ? "Disk replaced: " + gone[i][2] + " -> " : "New disk: ") + added[i].Name));
                    for (int i = added.Count; i < gone.Count; i++) said.Add(Say(0, "Disk gone: " + gone[i][2]));
                    if (write) Restart(kind);
                }
            }
            // the trends, per part (a new part starts its own): battery wear, disk health
            var t = trend.Where(r => r.Length >= 4).ToList(); string today = Today;
            foreach (var p in now)
            {
                if (p.Kind == "battery" && !double.IsNaN(p.Wear))
                {
                    t.RemoveAll(r => r[0] == today && r[1] == p.Id); t.Add(new[] { today, p.Id, "wear", p.Wear.ToString("0", CultureInfo.InvariantCulture) });
                    var old = t.Where(r => r[1] == p.Id && r[2] == "wear").Select(r => { DateTime d; double v; return DateTime.TryParseExact(r[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && double.TryParse(r[3], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? Tuple.Create(d, v) : null; })
                        .Where(x => x != null && (DateTime.Today - x.Item1).TotalDays >= 30 && (DateTime.Today - x.Item1).TotalDays <= 120).OrderBy(x => x.Item1).FirstOrDefault();
                    bool saidMonth = t.Any(r => r[1] == p.Id && r[2] == "said-wear" && string.CompareOrdinal(r[0], DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) > 0);
                    if (old != null && p.Wear - old.Item2 >= 8 && !saidMonth) { said.Add(Say(1, "Battery wear rose from " + old.Item2.ToString("0", CultureInfo.InvariantCulture) + "% to " + p.Wear.ToString("0", CultureInfo.InvariantCulture) + "% in " + (int)(DateTime.Today - old.Item1).TotalDays + " days")); t.Add(new[] { today, p.Id, "said-wear", "1" }); }
                }
                if (p.Kind == "disk" && p.Health != "" && p.Health != "unknown")
                {
                    var last = t.Where(r => r[1] == p.Id && r[2] == "health").OrderBy(r => r[0], StringComparer.Ordinal).LastOrDefault();
                    if (last == null || last[3] != p.Health) t.Add(new[] { today, p.Id, "health", p.Health });
                    if (last != null && last[3] == "healthy" && p.Health != "healthy") said.Add(SayMajor("Disk health turned " + p.Health + ": " + p.Name + " - back up what matters on it"));
                }
            }
            var cut = DateTime.Today.AddYears(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); t.RemoveAll(r => string.CompareOrdinal(r[0], cut) < 0);
            if (write && !Testing) { Store.Write("parts.txt", keep); Store.Write("parts-trend.txt", t); }
            return said;
        }
        static string Say(int lv, string text) { if (!Testing) Notes.Log("change", lv, text, "", "pc"); return text; }
        static string SayMajor(string text) { if (!Testing) Ledger.Major("hardware", 2, "hardware", text, "pc"); return "M " + text; }
        static void Restart(string kind) { string[] cs; if (Checks.TryGetValue(kind, out cs)) AdeeboMeter.Daily.ForgetChecks(cs); }
        // since when a part kind has been the one in the PC ("" = not known): "seen before" counts only after it
        public static DateTime Since(string kind)
        {
            var d = Store.Read("parts.txt").Where(r => r.Length >= 4 && r[0] == kind).Select(r => r[3]).OrderBy(x => x, StringComparer.Ordinal).LastOrDefault(); DateTime t;
            return d != null && DateTime.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue;
        }
        public static List<string[]> Now() { return Store.Read("parts.txt"); }
        public static List<string[]> Trend() { return Store.Read("parts-trend.txt", 20000); }
        // the event kinds that belong to a part
        public static string PartOf(string eventKind) { return eventKind == "battery" || eventKind == "charger" ? "battery" : eventKind == "disk" || eventKind == "storage" ? "disk" : eventKind == "memory" ? "memory" : ""; }
    }

    // ================================================================== networks: their place in your week, and their normal
    static class NetProfile
    {
        public sealed class N { public string Key = "", Label = "", Kind = ""; public double Minutes, Night, Work; public double[] Hour = Enumerable.Repeat(double.NaN, 24).ToArray(); public double[] HourGw = Enumerable.Repeat(double.NaN, 24).ToArray(); }
        // home: a third or more of its time at night (0-6) or the most-used network overall; office: most of its time on weekday
        // working hours; public: seen on fewer than 3 days of the 30 - otherwise "other"
        internal static string KindOf(double minutes, double night, double work, int days, bool most)
        {
            if (minutes < 30) return "other";
            if (night / minutes >= 0.15 || (most && work / minutes < 0.8)) return "home";
            if (work / minutes >= 0.7 && days >= 3) return "office";
            if (days < 3) return "public";
            return "other";
        }
        // the last 30 days of minutes, by network - asked by an agent or the Terminal (read on demand, a few MB of files)
        public static List<N> Build()
        {
            var by = new Dictionary<string, N>(); var vals = new Dictionary<string, List<double>[]>(); var gws = new Dictionary<string, List<double>[]>(); var days = new Dictionary<string, HashSet<DateTime>>();
            for (int i = 0; i < 30; i++)
            {
                var d = DateTime.Today.AddDays(-i); var day = History.Load(d);
                for (int r = 0; r < day.M.Count && r < day.Net.Count; r++)
                {
                    string key = day.Net[r]; if (key == "" || key == "offline") continue; var row = day.M[r]; int h = Math.Min(23, (int)(row[0] / 3600));
                    N n; if (!by.TryGetValue(key, out n)) { by[key] = n = new N { Key = key }; vals[key] = Enumerable.Range(0, 24).Select(x => new List<double>()).ToArray(); gws[key] = Enumerable.Range(0, 24).Select(x => new List<double>()).ToArray(); days[key] = new HashSet<DateTime>(); }
                    n.Minutes++; days[key].Add(d); if (h < 6) n.Night++; if (d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday && h >= 9 && h < 17) n.Work++;
                    if (!double.IsNaN(row[6])) vals[key][h].Add(row[6]); if (!double.IsNaN(row[5])) gws[key][h].Add(row[5]);
                }
            }
            double most = by.Values.Select(x => x.Minutes).DefaultIfEmpty(0).Max();
            foreach (var n in by.Values)
            {
                n.Label = Baseline.LabelOf(n.Key); if (n.Label == "") n.Label = n.Key;
                n.Kind = KindOf(n.Minutes, n.Night, n.Work, days[n.Key].Count, n.Minutes == most);
                for (int h = 0; h < 24; h++) { n.Hour[h] = Mid(vals[n.Key][h]); n.HourGw[h] = Mid(gws[n.Key][h]); }
            }
            return by.Values.OrderByDescending(x => x.Minutes).ToList();
        }
        internal static double Mid(List<double> l) { if (l.Count == 0) return double.NaN; var s = l.OrderBy(x => x).ToList(); return s[s.Count / 2]; }
        internal static double P95(List<double> l) { if (l.Count == 0) return double.NaN; var s = l.OrderBy(x => x).ToList(); return s[Math.Min(s.Count - 1, (int)Math.Ceiling(s.Count * 0.95) - 1)]; }
    }

    // ================================================================== the passport: a line a day per network, a year
    static class Passport
    {
        static string FileOf(int year) { return Path.Combine(Ledger.Dir, "passport-" + year.ToString(CultureInfo.InvariantCulture) + ".csv"); }
        static string N(double v) { return double.IsNaN(v) ? "" : v.ToString("0.#", CultureInfo.InvariantCulture); }
        // date,network key,minutes,router middle,internet middle,internet slow 5%,loss %,problem minutes,label
        internal static List<string> DayLines(DateTime d, History.Day day)
        {
            var groups = new Dictionary<string, List<double[]>>();
            for (int r = 0; r < day.M.Count && r < day.Net.Count; r++) { string key = day.Net[r]; if (key == "" || key == "offline") continue; List<double[]> l; if (!groups.TryGetValue(key, out l)) groups[key] = l = new List<double[]>(); l.Add(day.M[r]); }
            var lines = new List<string>();
            foreach (var g in groups)
            {
                var rows = g.Value; Func<int, List<double>> col = c => rows.Select(x => x[c]).Where(x => !double.IsNaN(x) && x >= 0).ToList();
                double loss = col(11).DefaultIfEmpty(double.NaN).Average(); int bad = rows.Count(x => x[1] == 2);
                string label = Baseline.LabelOf(g.Key).Replace(',', ' ');
                lines.Add(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "," + g.Key.Replace(',', ' ') + "," + rows.Count + "," + N(NetProfile.Mid(col(5))) + "," + N(NetProfile.Mid(col(6))) + "," + N(NetProfile.P95(col(6))) + "," + N(loss) + "," + bad + "," + label);
            }
            return lines;
        }
        // the night after: yesterday's lines (and any missed days of the last 30)
        public static void Roll()
        {
            var st = Store.Read("passport-state.txt"); DateTime last = DateTime.Today.AddDays(-31); DateTime t0;
            if (st.Count > 0 && st[0].Length > 0 && DateTime.TryParseExact(st[0][0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t0) && t0 > last) last = t0;
            for (var d = last.AddDays(1); d < DateTime.Today; d = d.AddDays(1))
            {
                var lines = DayLines(d, History.Load(d));
                if (lines.Count > 0) try { Directory.CreateDirectory(Ledger.Dir); File.AppendAllText(FileOf(d.Year), string.Join("\r\n", lines) + "\r\n"); } catch (IOException e) { Program.Log("passport: " + e.Message); return; }
                Store.Write("passport-state.txt", new[] { new[] { d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) } });
            }
            try { foreach (var f in Directory.Exists(Ledger.Dir) ? Directory.GetFiles(Ledger.Dir, "passport-????.csv") : new string[0]) { int y; if (int.TryParse(Path.GetFileName(f).Substring(9, 4), out y) && y < DateTime.Today.Year - 1) File.Delete(f); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        // a month per network: the days' lines added up (minutes weigh each day's middle)
        public static List<Dictionary<string, object>> Months(int months)
        {
            var from = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-(months - 1)); var rows = new List<string[]>();
            for (int y = from.Year; y <= DateTime.Today.Year; y++) { var f = FileOf(y); if (File.Exists(f)) try { rows.AddRange(File.ReadAllLines(f).Select(s => s.Split(',')).Where(c => c.Length >= 9 && string.CompareOrdinal(c[0], from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) >= 0)); } catch (IOException) { } }
            Func<string, double> P = s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
            var res = new List<Dictionary<string, object>>();
            foreach (var g in rows.GroupBy(c => c[0].Substring(0, 7) + "|" + c[1]).OrderByDescending(g => g.Key, StringComparer.Ordinal))
            {
                double mins = g.Sum(c => P(c[2])); Func<int, double> W = i => { var v = g.Where(c => !double.IsNaN(P(c[i]))).ToList(); double w = v.Sum(c => P(c[2])); return w > 0 ? v.Sum(c => P(c[i]) * P(c[2])) / w : double.NaN; };
                Func<double, object> R = v => double.IsNaN(v) ? (object)"" : Math.Round(v, 1);
                res.Add(new Dictionary<string, object> { { "month", g.Key.Substring(0, 7) }, { "network", g.Select(c => c[8]).FirstOrDefault(x => x != "") ?? "" }, { "days_measured", (double)g.Count() }, { "hours_measured", Math.Round(mins / 60, 1) },
                    { "router_ms", R(W(3)) }, { "internet_ms", R(W(4)) }, { "internet_slow_5pct_ms", R(g.Select(c => P(c[5])).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Max()) }, { "loss_pct", R(W(6)) }, { "problem_minutes", (double)g.Sum(c => P(c[7])) } });
            }
            return res;
        }
    }

    // ================================================================== the busiest programs each hour, a year
    static class AppHistory
    {
        static readonly object k = new object(); static readonly Dictionary<string, double[]> hour = new Dictionary<string, double[]>(); static DateTime hourOf = DateTime.MinValue;   /* name -> {cpu sum, minutes, memory max MB} */
        static string FileOf(DateTime t) { return Path.Combine(Ledger.Dir, "apps-" + t.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); }
        // once a minute: the top programs by CPU and by memory right now
        public static void Minute(Snap s)
        {
            if (s == null || !Cfg.History || Report.Active) return;
            var now = DateTime.Now; var h = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0); string flush = null;
            lock (k)
            {
                if (hourOf != DateTime.MinValue && hourOf != h) flush = Lines(hourOf);
                if (hourOf != h) { hour.Clear(); hourOf = h; }
                foreach (var a in (s.TopCpu ?? new List<AppStat>()).Take(5).Concat((s.TopMem ?? new List<AppStat>()).Take(5)))
                {
                    if (a == null || string.IsNullOrEmpty(a.Name)) continue; string n = a.Name.Replace(',', ' ');
                    double[] v; if (!hour.TryGetValue(n, out v)) { if (hour.Count >= 40) continue; hour[n] = v = new double[3]; }
                    if (v[1] < 60) { v[0] += double.IsNaN(a.Cpu) ? 0 : a.Cpu; v[1]++; } v[2] = Math.Max(v[2], a.Mem / 1048576.0);
                }
            }
            if (flush != null) try { Directory.CreateDirectory(Ledger.Dir); File.AppendAllText(FileOf(hourOf.AddHours(-1)), flush); } catch (IOException e) { Program.Log("app history: " + e.Message); }
        }
        // hour,program,average CPU % while in the top,highest memory MB,minutes in the top - the 10 busiest of the hour
        static string Lines(DateTime h)
        {
            var sb = new StringBuilder();
            foreach (var kv in hour.OrderByDescending(x => x.Value[0] / Math.Max(1, x.Value[1]) + x.Value[2] / 1000).Take(10))
                sb.Append(h.ToString("yyyy-MM-ddTHH", CultureInfo.InvariantCulture)).Append(',').Append(kv.Key).Append(',').Append((kv.Value[0] / Math.Max(1, kv.Value[1])).ToString("0.#", CultureInfo.InvariantCulture)).Append(',').Append(kv.Value[2].ToString("0", CultureInfo.InvariantCulture)).Append(',').Append(kv.Value[1].ToString("0", CultureInfo.InvariantCulture)).Append("\r\n");
            return sb.ToString();
        }
        public static List<string[]> Read(DateTime from, string app)
        {
            var r = new List<string[]>();
            try
            {
                if (!Directory.Exists(Ledger.Dir)) return r;
                foreach (var f in Directory.GetFiles(Ledger.Dir, "apps-????-??.csv").OrderBy(x => x, StringComparer.Ordinal))
                    foreach (var s in File.ReadLines(f)) { var c = s.Split(','); if (c.Length < 5) continue; DateTime t; if (!DateTime.TryParseExact(c[0], "yyyy-MM-ddTHH", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || t < from) continue; if (app != "" && c[1].IndexOf(app, StringComparison.OrdinalIgnoreCase) < 0) continue; r.Add(c); if (r.Count >= 20000) return r; }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("app history read: " + e.Message); }
            return r;
        }
        public static void Prune() { try { var cut = DateTime.Today.AddMonths(-12); foreach (var f in Directory.Exists(Ledger.Dir) ? Directory.GetFiles(Ledger.Dir, "apps-????-??.csv") : new string[0]) { DateTime m; if (DateTime.TryParseExact(Path.GetFileName(f).Substring(5, 7), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out m) && m.AddMonths(1) < cut) File.Delete(f); } } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    // ================================================================== notes on incidents: one assistant hands over to the next
    static class IncNotes
    {
        public const int MaxLen = 1000, PerIncident = 20;
        public static List<string[]> Of(long inc) { string id = inc.ToString(CultureInfo.InvariantCulture); return Store.Read("incident-notes.txt").Where(r => r.Length >= 4 && r[0] == id).ToList(); }
        public static string Add(long inc, string who, string text)
        {
            text = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim(); if (text == "") return "Write the note (text).";
            if (text.Length > MaxLen) text = text.Substring(0, MaxLen);
            var all = Store.Read("incident-notes.txt").Where(r => r.Length >= 4).ToList(); string id = inc.ToString(CultureInfo.InvariantCulture);
            if (all.Count(r => r[0] == id) >= PerIncident) return "This incident has " + PerIncident + " notes already.";
            all.Add(new[] { id, DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), who, text });
            if (all.Count > 500) all.RemoveRange(0, all.Count - 500);
            Store.Write("incident-notes.txt", all); return "";
        }
    }

    // ================================================================== evidence for the ISP report: the record behind the test
    static class IspEvidence
    {
        public static List<string[]> IspRows()
        {
            var rows = new List<string[]>();
            var incs = Ledger.Incidents(DateTime.Now.AddDays(-30)).Where(i => ("," + i.Kinds + ",").Contains(",inet,") || ("," + i.Kinds + ",").Contains(",gw,")).ToList();
            var pass = Passport.Months(2);
            if (incs.Count == 0 && pass.Count == 0) return rows;
            rows.Add(new[] { "-1", "YOUR RECORD · LAST 30 DAYS", "measured on this PC every minute, kept with the seconds around each problem", "", "h" });
            if (incs.Count > 0)
            {
                var longest = incs.OrderByDescending(i => i.Last - i.Start).First(); int maj = incs.Count(i => i.Major);
                rows.Add(new[] { maj > 0 ? "2" : "1", "Internet problems", incs.Count + (incs.Count == 1 ? " incident" : " incidents") + (maj > 0 ? " (" + maj + " major)" : "") + " · longest " + Math.Max(1, (int)Math.Round((longest.Last - longest.Start).TotalMinutes)) + " min on " + longest.Start.ToString("d MMM HH:mm", CultureInfo.InvariantCulture), "Each one keeps the seconds before, during and after it - History lists them; an AI assistant can read them (incidents).", "h" });
            }
            foreach (var p in pass.Take(2))
                rows.Add(new[] { "3", "Month " + p["month"] + (Convert.ToString(p["network"], CultureInfo.InvariantCulture) != "" ? " · " + p["network"] : ""), "internet " + p["internet_ms"] + " ms (slow 5%: " + p["internet_slow_5pct_ms"] + " ms) · loss " + p["loss_pct"] + "% · " + p["hours_measured"] + " h measured · " + p["problem_minutes"] + " problem minutes", "", "h" });
            return rows;
        }
    }
}
