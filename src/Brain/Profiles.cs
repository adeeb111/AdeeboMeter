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
                var bats = new Dictionary<string, P>(StringComparer.OrdinalIgnoreCase); var design = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);   /* each battery by Windows' name for it: a laptop can have two */
                HwSpecs.Wmi(@"\\.\root\wmi", "SELECT InstanceName, SerialNumber, ManufactureName, DeviceName, DesignedCapacity FROM BatteryStaticData", o =>
                {
                    string id = (HwSpecs.S(o["SerialNumber"]).Trim() + "|" + HwSpecs.S(o["DesignedCapacity"]).Trim()).Trim('|'), name = (HwSpecs.S(o["ManufactureName"]).Trim() + " " + HwSpecs.S(o["DeviceName"]).Trim()).Trim(), inst = HwSpecs.S(o["InstanceName"]).Trim(); if (id == "") return;
                    if (bats.Values.Any(b => b.Id == id)) id += "#" + (bats.Count + 1).ToString(CultureInfo.InvariantCulture); bats[inst] = new P { Kind = "battery", Id = id, Name = name != "" ? name : "Battery" }; design[inst] = HwSpecs.D(o["DesignedCapacity"]);
                });
                HwSpecs.Wmi(@"\\.\root\wmi", "SELECT InstanceName, FullChargedCapacity FROM BatteryFullChargedCapacity", o => { P b; string inst = HwSpecs.S(o["InstanceName"]).Trim(); double full = HwSpecs.D(o["FullChargedCapacity"]); if (bats.TryGetValue(inst, out b) && design[inst] > 0 && full > 0) b.Wear = Math.Max(0, Math.Round(100 * (1 - full / design[inst]))); });
                l.AddRange(bats.Values);
                HwSpecs.Wmi(@"\\.\root\Microsoft\Windows\Storage", "SELECT SerialNumber, FriendlyName, HealthStatus, BusType FROM MSFT_PhysicalDisk", o =>
                {
                    string sn = HwSpecs.S(o["SerialNumber"]).Trim(); if (sn == "") return; double bus = HwSpecs.D(o["BusType"]); if (bus == 7 || bus == 12) return;   /* gaps4: a USB stick or SD card isn't a part of the PC - unplugging one said "Disk gone" and restarted the disk's history */
                    int hs = (int)HwSpecs.D(o["HealthStatus"]);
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
        // its own file: parts.txt is the file encryption's list of temporary files, and that list is deleted at every start - so a part
        // swapped with the PC off was never noticed (21 Dec)
        internal const string ListFile = "pc-parts.txt";
        public static List<string> Daily() { return Compare(Read(), Store.Read(ListFile), Store.Read("parts-trend.txt", 20000), true); }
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
                if (kind == "battery" && (added.Count == 0 || gone.Count == 0)) continue;   /* a second battery put in, taken out or read for the first time: nothing was replaced */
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
            var cut = ClockGuard.Cut(DateTime.Today.AddYears(-1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); t.RemoveAll(r => string.CompareOrdinal(r[0], cut) < 0);
            if (write && !Testing) { Store.Write(ListFile, keep); Store.Write("parts-trend.txt", t); }
            return said;
        }
        static string Say(int lv, string text) { if (!Testing) Notes.Log("change", lv, text, "", "pc"); return text; }
        static string SayMajor(string text) { if (!Testing) Ledger.Major("hardware", 2, "hardware", text, "pc"); return "M " + text; }
        static void Restart(string kind) { string[] cs; if (Checks.TryGetValue(kind, out cs)) AdeeboMeter.Daily.ForgetChecks(cs); }
        // since when a part kind has been the one in the PC ("" = not known): "seen before" counts only after it
        public static DateTime Since(string kind)
        {
            var d = Store.Read(ListFile).Where(r => r.Length >= 4 && r[0] == kind).Select(r => r[3]).OrderBy(x => x, StringComparer.Ordinal).LastOrDefault(); DateTime t;
            return d != null && DateTime.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue;
        }
        public static List<string[]> Now() { return Store.Read(ListFile); }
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
        internal static double Mid(List<double> l) { return Ring.Middle(l.ToArray()); }   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */
        internal static double P95(List<double> l) { if (l.Count == 0) return double.NaN; var s = l.OrderBy(x => x).ToList(); return s[Math.Min(s.Count - 1, (int)Math.Ceiling(s.Count * 0.95) - 1)]; }
    }

    // ================================================================== the passport: a line a day per network, a year
    static class Passport
    {
        static string FileOf(int year) { return Path.Combine(Ledger.Dir, "passport-" + year.ToString(CultureInfo.InvariantCulture) + ".csv"); }
        static string N(double v) { return double.IsNaN(v) ? "" : v.ToString("0.#", CultureInfo.InvariantCulture); }
        // date,network key,minutes,router middle,internet middle,internet slow 5%,loss %,problem minutes,label,internet minutes by ms
        // (QA 21 Dec round 4, BUG-65: "ms:count;..." lets a month's slowest 5% come from all its minutes)
        // 22 Dec (numbers): problem minutes were every red minute, a busy PC's too (928 in two days, 11 of them the line's). Now
        // only minutes with a measured line problem (LineBad), empty when the router's silence leaves it unknown; then the rule's
        // number and, for this PC alone, the minutes only the PC was busy. A line without a rule number was counted the old way.
        internal const int Rule = 2;
        // a minute of the line's trouble: the router answered (home was fine), and checks past it were lost or slow for this network
        internal static bool LineBad(double[] x, double usualNet = double.NaN)
        {
            if (x == null || x.Length < 12 || double.IsNaN(x[5]) || x[5] < 0) return false;
            // 1 Jan 2027: checks lost while the router itself was slow or losing them too were lost at home (bad Wi-Fi), not on the line
            if (x[11] >= 30) return x[5] <= Situation.RouterAmber && !(x.Length > History.GwLost && x[History.GwLost] * 2 >= x[11]);   /* 3 of the last 10 checks, as Situation.LossSeen asks */
            double net = x[6]; if (double.IsNaN(net) || Situation.SlowLv(net, usualNet, Situation.NetAmber, Situation.NetRed, Situation.NetAmber) == 0) return false;
            return x[5] <= Situation.RouterAmber || net - x[5] > Situation.NetAmber;
        }
        static bool PcBusy(double[] x) { return x[1] == 2 && (x[2] > 80 || x[3] > 90); }
        // the line's minutes of one network's day; -1 = can't tell (checks were lost or slow, and the router never answered that day)
        internal static int LineMinutes(List<double[]> rows, List<bool> vpn, double usualNet)
        {
            int bad = 0; bool router = false, trouble = false;
            for (int i = 0; i < rows.Count; i++)
            {
                if (vpn[i]) continue;   /* through a VPN the time is the VPN's too - not held against the provider */
                var x = rows[i]; if (!double.IsNaN(x[5]) && x[5] >= 0) router = true;
                if (LineBad(x, usualNet)) bad++; else if (x[11] >= 30 || x[6] > Situation.NetAmber) trouble = true;
            }
            return !router && trouble ? -1 : bad;
        }
        internal static List<string> DayLines(DateTime d, History.Day day)
        {
            var groups = new Dictionary<string, List<double[]>>(); var vpn = new Dictionary<string, List<bool>>();
            for (int r = 0; r < day.M.Count && r < day.Net.Count; r++) { string key = day.Net[r]; if (key == "" || key == "offline") continue; List<double[]> l; if (!groups.TryGetValue(key, out l)) { groups[key] = l = new List<double[]>(); vpn[key] = new List<bool>(); } l.Add(day.M[r]); vpn[key].Add(r < day.Link.Count && (day.Link[r] ?? "").Contains("v")); }
            var lines = new List<string>();
            foreach (var g in groups)
            {
                var rows = g.Value; Func<int, List<double>> col = c => rows.Select(x => x[c]).Where(x => !double.IsNaN(x) && x >= 0).ToList();
                double loss = col(11).DefaultIfEmpty(double.NaN).Average(); double ug, un; Baseline.Usual(g.Key, out ug, out un);
                int bad = LineMinutes(rows, vpn[g.Key], un), i0 = 0, busy = rows.Count(x => { bool v = vpn[g.Key][i0++]; return PcBusy(x) && (v || !LineBad(x, un)); });
                string label = Baseline.LabelOf(g.Key).Replace(',', ' ');
                lines.Add(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "," + g.Key.Replace(',', ' ') + "," + rows.Count + "," + N(NetProfile.Mid(col(5))) + "," + N(NetProfile.Mid(col(6))) + "," + N(NetProfile.P95(col(6))) + "," + N(loss) + "," + (bad < 0 ? "" : bad.ToString(CultureInfo.InvariantCulture)) + "," + label + "," + Hist(col(6)) + "," + Rule + "," + busy);
            }
            return lines;
        }
        // a day's internet minutes by whole ms: "20:3;900:1" (a few hundred bytes - the minutes themselves stay in History)
        internal static string Hist(List<double> v)
        {
            return string.Join(";", v.Where(x => !double.IsNaN(x) && x >= 0).GroupBy(x => (long)Math.Round(x)).OrderBy(g => g.Key).Select(g => g.Key.ToString(CultureInfo.InvariantCulture) + ":" + g.Count().ToString(CultureInfo.InvariantCulture)));
        }
        // the slowest 5% of every minute in the days' counts - the same rank as NetProfile.P95 (NaN when none)
        internal static double P95Hist(IEnumerable<string> days)
        {
            var all = new SortedDictionary<long, long>(); long n = 0;
            foreach (var d in days)
                foreach (var part in (d ?? "").Split(';'))
                {
                    int i = part.IndexOf(':'); long ms, c; if (i <= 0) continue;
                    if (!long.TryParse(part.Substring(0, i), NumberStyles.Integer, CultureInfo.InvariantCulture, out ms) || !long.TryParse(part.Substring(i + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out c) || c <= 0) continue;
                    long had; all.TryGetValue(ms, out had); all[ms] = had + c; n += c;
                }
            if (n == 0) return double.NaN;
            long rank = Math.Min(n, (long)Math.Ceiling(n * 0.95)), seen = 0;
            foreach (var kv in all) { seen += kv.Value; if (seen >= rank) return kv.Key; }
            return double.NaN;
        }
        // the night after: yesterday's lines (and any missed days of the last 30)
        public static void Roll()
        {
            if (!ClockGuard.Good) return;
            foreach (var f in Files()) try { Recount(f); } catch (IOException e) { Program.Log("passport recount: " + e.Message); }
            foreach (var f in Files()) Merge(f, null);   /* 21 Dec (Tomas 1): a file the 1.1.9 test builds filled with the same days again and again */
            DateTime last = DateTime.Today.AddDays(-31), mark = Store.DayMark("passport-state.txt"); if (mark > last) last = mark;
            for (var d = last.AddDays(1); d < DateTime.Today; d = d.AddDays(1))
            {
                var lines = DayLines(d, History.Load(d));
                if (lines.Count > 0) try { Directory.CreateDirectory(Ledger.Dir); Merge(FileOf(d.Year), lines); } catch (IOException e) { Program.Log("passport: " + e.Message); return; }
                Store.SetDayMark("passport-state.txt", d);
            }
            try { foreach (var f in Files()) { int y; if (int.TryParse(Path.GetFileName(f).Substring(9, 4), out y) && y < DateTime.Today.Year - 1) File.Delete(f); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        internal static bool OldRule(string[] c) { int v; return c.Length < 11 || !int.TryParse(c[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out v) || v < Rule; }
        // days counted the old way are counted again from their minutes, while History still has them all; a day whose minutes
        // are gone keeps its line as it is, and Months leaves its problem minutes out
        internal static void Recount(string f)
        {
            var lines = File.ReadAllLines(f).ToList(); var fresh = new Dictionary<string, List<string>>(); bool any = false;
            for (int i = 0; i < lines.Count; i++)
            {
                var c = lines[i].Split(','); DateTime d; double was;
                if (c.Length < 9 || !OldRule(c) || !DateTime.TryParseExact(c[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || d >= DateTime.Today || !double.TryParse(c[2], NumberStyles.Float, CultureInfo.InvariantCulture, out was)) continue;
                List<string> now; if (!fresh.TryGetValue(c[0], out now)) { var day = History.Load(d); fresh[c[0]] = now = day == null ? new List<string>() : DayLines(d, day); }
                foreach (var s in now) { var n = s.Split(','); double mins; if (n[1] == c[1] && double.TryParse(n[2], NumberStyles.Float, CultureInfo.InvariantCulture, out mins) && mins >= was) { if (n[8] == "") { n[8] = c[8]; } lines[i] = string.Join(",", n); any = true; } }
            }
            if (!any) return;
            string tmp = Program.TmpFor(f); Program.WriteFlushed(tmp, lines, null); Program.ReplaceFile(tmp, f);
        }
        static string[] Files() { return Directory.Exists(Ledger.Dir) ? Directory.GetFiles(Ledger.Dir, "passport-????.csv") : new string[0]; }
        // one line a day and network, whatever the file or a second run brings: the last one written stays, in its first place
        internal static List<string> OnePerDay(IEnumerable<string> lines)
        {
            var at = new Dictionary<string, int>(StringComparer.Ordinal); var r = new List<string>();
            foreach (var s in lines) { var c = s.Split(','); string key = c.Length >= 2 ? c[0] + "," + c[1] : s; int i; if (at.TryGetValue(key, out i)) r[i] = s; else { at[key] = r.Count; r.Add(s); } }
            return r;
        }
        internal static void Merge(string f, List<string> add)
        {
            var had = File.Exists(f) ? File.ReadAllLines(f) : new string[0]; var now = OnePerDay(had.Concat(add ?? new List<string>()));
            if (now.SequenceEqual(had)) return;
            string tmp = Program.TmpFor(f); Program.WriteFlushed(tmp, now, null); Program.ReplaceFile(tmp, f);
        }
        // a month per network: the days' lines added up (minutes weigh each day's middle)
        public static List<Dictionary<string, object>> Months(int months)
        {
            var from = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-(months - 1)); var rows = new List<string[]>();
            for (int y = from.Year; y <= DateTime.Today.Year; y++) { var f = FileOf(y); if (File.Exists(f)) try { rows.AddRange(OnePerDay(File.ReadAllLines(f)).Select(s => s.Split(',')).Where(c => { DateTime dd; return c.Length >= 9 && DateTime.TryParseExact(c[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dd) && dd >= from && dd <= DateTime.Today.AddDays(1); })); }   /* a line without a whole date is skipped, never a crash */ catch (IOException) { } }
            Func<string, double> P = s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
            var res = new List<Dictionary<string, object>>();
            foreach (var g in rows.GroupBy(c => c[0].Substring(0, 7) + "|" + c[1]).OrderByDescending(g => g.Key, StringComparer.Ordinal))
            {
                double mins = g.Sum(c => P(c[2])); Func<int, double> W = i => { var v = g.Where(c => !double.IsNaN(P(c[i]))).ToList(); double w = v.Sum(c => P(c[2])); return w > 0 ? v.Sum(c => P(c[i]) * P(c[2])) / w : double.NaN; };
                Func<double, object> R = v => double.IsNaN(v) ? (object)"" : Math.Round(v, 1);
                // QA 21 Dec round 4 (BUG-65): the month's slowest 5% over all its minutes; a month with older lines (no minute counts) says it is the slowest day's
                var counted = g.Where(c => !OldRule(c)).ToList(); Func<int, double> sum = i => { var v = counted.Where(c => c.Length > i).Select(c => P(c[i])).Where(x => !double.IsNaN(x)).ToList(); return v.Count == 0 ? double.NaN : v.Sum(); };   /* no day counted by today's rule = empty, never 0 */
                bool allMin = g.All(c => c.Length >= 10); double slow = allMin ? P95Hist(g.Select(c => c[9])) : g.Select(c => P(c[5])).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Max();
                res.Add(new Dictionary<string, object> { { "month", g.Key.Substring(0, 7) }, { "network", g.Select(c => c[8]).FirstOrDefault(x => x != "") ?? "" }, { "days_measured", (double)g.Count() }, { "hours_measured", Math.Round(mins / 60, 1) },
                    { "router_ms", R(W(3)) }, { "internet_ms", R(W(4)) }, { "internet_slow_5pct_ms", R(slow) }, { "internet_slow_5pct_from", allMin ? "every minute of the month" : "the slowest day (lines from before 21 Dec 2026 keep only each day's figure)" }, { "loss_pct", R(W(6)) }, { "problem_minutes", R(sum(7)) },
                    { "problem_minutes_are", "minutes the router answered but checks past it were lost (3 in 10 or more) or slow for this network; none measured through a VPN" }, { "problem_minutes_from_days", (double)counted.Count(c => c[7] != "") }, { "days_counted_the_old_way", (double)(g.Count() - counted.Count) }, { "pc_busy_minutes", R(sum(11)) } });
            }
            return res;
        }
    }

    // ================================================================== the busiest programs each hour, a year
    // QA 21 Dec round 4: one line per program and hour - hour,program,average CPU % (empty = never read),highest memory MB,
    // minutes in the top,minutes its CPU was read. The program is escaped without loss (%2C for a comma, %25 for %); a line
    // of 5 columns (before 21 Dec) is read as it was written. A partial hour written at exit and the rest of it written later
    // are merged when read, never counted twice.
    static class AppHistory
    {
        static readonly object k = new object(); static readonly Dictionary<string, double[]> hour = new Dictionary<string, double[]>(StringComparer.Ordinal); static DateTime hourOf = DateTime.MinValue;   /* name -> {cpu sum, minutes cpu read, memory max MB, minutes in the top} */
        internal const int Cap = 40, PerHour = 10, ReadCap = 20000;
        static bool hooked;
        static string FileOf(DateTime t) { return Path.Combine(Ledger.Dir, "apps-" + t.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); }
        // once a minute: the top programs by CPU and by memory right now
        public static void Minute(Snap s)
        {
            if (s == null || !Cfg.History || Report.Active) return;
            Hook(); Record(s.TopCpu, s.TopMem, DateTime.Now);
        }
        // QA 21 Dec round 4 (BUG-55): the hour so far is written when AdeeboMeter quits (AppTrack.Flush), when Windows ends the
        // session, or when the process ends any other tidy way
        static void Hook()
        {
            if (hooked) return; hooked = true;
            try { AppDomain.CurrentDomain.ProcessExit += delegate { Flush(); }; Microsoft.Win32.SystemEvents.SessionEnded += delegate { Flush(); }; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("app history hook: " + e.Message); }
        }
        // 22 Dec: "Delete all saved history" - the running hour goes too (it was written at the next close, programs of before with it)
        static readonly object wk = new object();
        internal static void Forget() { lock (k) { hour.Clear(); hourOf = DateTime.MinValue; } lock (wk) { } }
        internal static void ResetForTest() { lock (k) { hour.Clear(); hourOf = DateTime.MinValue; } }
        internal static int TrackedForTest { get { lock (k) return hour.Count; } }
        // the weight of a program in its hour: its CPU over the hour (CPU-minutes / 60) plus its memory in GB
        static double Sig(double[] v) { return v[0] / 60 + v[2] / 1000; }
        static void Add(double[] v, double cpu, double mb)
        {
            v[2] = Math.Max(v[2], mb); if (v[3] >= 60) return; v[3]++;
            if (!double.IsNaN(cpu)) { v[0] += cpu; v[1]++; }   /* QA 21 Dec round 4 (BUG-52): a CPU not read is missing, never 0 */
        }
        internal static void Record(List<AppStat> cpu, List<AppStat> mem, DateTime now)
        {
            var h = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0); string flush = null; DateTime flushOf = DateTime.MinValue;
            // QA 21 Dec round 4 (BUG-51): a program in both lists is one program this minute - its CPU reading and its highest memory
            var seen = new Dictionary<string, double[]>(StringComparer.Ordinal);
            foreach (var a in (cpu ?? new List<AppStat>()).Take(5).Concat((mem ?? new List<AppStat>()).Take(5)))
            {
                if (a == null || string.IsNullOrEmpty(a.Name)) continue;
                double c = a.NoCpu || double.IsNaN(a.Cpu) || double.IsInfinity(a.Cpu) || a.Cpu < 0 ? double.NaN : a.Cpu, mb = Math.Max(0, a.Mem / 1048576.0);
                double[] x; if (!seen.TryGetValue(a.Name, out x)) { seen[a.Name] = new[] { c, mb }; continue; }
                if (double.IsNaN(x[0])) x[0] = c; else if (!double.IsNaN(c)) x[0] = Math.Max(x[0], c); x[1] = Math.Max(x[1], mb);
            }
            int ep;
            lock (k)
            {
                ep = Days.Epoch; if (hourOf != h) { if (hourOf != DateTime.MinValue && hour.Count > 0) { flush = Lines(hourOf); flushOf = hourOf; } hour.Clear(); hourOf = h; }
                foreach (var kv in seen)
                {
                    double[] v;
                    if (hour.TryGetValue(kv.Key, out v)) { Add(v, kv.Value[0], kv.Value[1]); continue; }
                    v = new double[4]; Add(v, kv.Value[0], kv.Value[1]);
                    // QA 21 Dec round 4 (BUG-53): 40 kept - the least of them makes way for a newcomer that outweighs it
                    if (hour.Count >= Cap)
                    {
                        string low = null; double lowSig = double.MaxValue;
                        foreach (var e in hour) { double sg = Sig(e.Value); if (sg < lowSig || (sg == lowSig && string.CompareOrdinal(e.Key, low) > 0)) { lowSig = sg; low = e.Key; } }
                        if (low == null || lowSig >= Sig(v)) continue;
                        hour.Remove(low);
                    }
                    hour[kv.Key] = v;
                }
            }
            if (flush != null) Write(flushOf, flush, ep);   /* QA 21 Dec round 4 (BUG-56): the file of the hour the lines belong to, not of now */
        }
        // the hour so far, written now (quit, session end); what follows in the same hour is merged with it when read
        public static void Flush()
        {
            string s = null; DateTime of; int ep;
            lock (k) { ep = Days.Epoch; of = hourOf; if (hourOf != DateTime.MinValue && hour.Count > 0) s = Lines(hourOf); hour.Clear(); }
            if (s != null) Write(of, s, ep);
        }
        static void Write(DateTime of, string lines, int ep)
        {
            try { lock (wk) { if (ep != Days.Epoch) return; Directory.CreateDirectory(Ledger.Dir); File.AppendAllText(FileOf(of), lines); } }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("app history: " + e.Message); }
        }
        // the 10 weightiest of the hour (caller holds k)
        static string Lines(DateTime h)
        {
            var sb = new StringBuilder(); var ci = CultureInfo.InvariantCulture;
            foreach (var kv in hour.OrderByDescending(x => Sig(x.Value)).ThenBy(x => x.Key, StringComparer.Ordinal).Take(PerHour))
            {
                var v = kv.Value;
                sb.Append(h.ToString("yyyy-MM-ddTHH", ci)).Append(',').Append(Esc(kv.Key)).Append(',').Append(v[1] > 0 ? (v[0] / v[1]).ToString("0.#", ci) : "").Append(',')
                  .Append(v[2].ToString("0", ci)).Append(',').Append(v[3].ToString("0", ci)).Append(',').Append(v[1].ToString("0", ci)).Append("\r\n");
            }
            return sb.ToString();
        }
        // QA 21 Dec round 4 (BUG-54): lossless - "a,b" and "a b" stay two programs
        internal static string Esc(string s) { return (s ?? "").Replace("%", "%25").Replace(",", "%2C").Replace("\r", "%0D").Replace("\n", "%0A"); }
        internal static string Unesc(string s)
        {
            if (s.IndexOf('%') < 0) return s; var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                string e = s[i] == '%' && i + 2 < s.Length ? s.Substring(i, 3) : "";
                if (e == "%25") { sb.Append('%'); i += 2; } else if (e == "%2C") { sb.Append(','); i += 2; } else if (e == "%0D") { sb.Append('\r'); i += 2; } else if (e == "%0A") { sb.Append('\n'); i += 2; } else sb.Append(s[i]);
            }
            return sb.ToString();
        }
        internal static double Num(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        // the average CPU of rows, each hour weighed by the minutes its CPU was read (QA 21 Dec round 4, BUG-58)
        internal static double AvgCpu(IEnumerable<string[]> rows)
        {
            double s = 0, w = 0; foreach (var c in rows) { double v = Num(c[2]), n = c.Length > 5 ? Num(c[5]) : double.NaN; if (double.IsNaN(v) || double.IsNaN(n) || n <= 0) continue; s += v * n; w += n; }
            return w > 0 ? s / w : double.NaN;
        }
        sealed class Row { public DateTime T; public string Name; public double CpuSum, CpuMin, Mem, Min; }
        public static List<string[]> Read(DateTime from, string app) { bool cut; return Read(from, DateTime.MaxValue, app, out cut); }
        // QA 21 Dec round 4 (BUG-57): newest first, so a cap keeps the newest (truncated says so); one row per hour and program
        // (BUG-55: the parts of an hour merged), in time order: hour, program, cpu ("" = not read), memory MB, minutes, cpu minutes
        internal static List<string[]> Read(DateTime from, DateTime to, string app, out bool truncated)
        {
            truncated = false; var by = new Dictionary<string, Row>(StringComparer.Ordinal); DateTime oldest = DateTime.MaxValue; bool stop = false; var ci = CultureInfo.InvariantCulture;
            try
            {
                if (Directory.Exists(Ledger.Dir))
                    foreach (var f in Directory.GetFiles(Ledger.Dir, "apps-????-??.csv").OrderByDescending(x => x, StringComparer.Ordinal))
                    {
                        if (stop) break;
                        DateTime m; if (!DateTime.TryParseExact(Path.GetFileName(f).Substring(5, 7), "yyyy-MM", ci, DateTimeStyles.None, out m)) continue;
                        int mi = m.Year * 12 + m.Month;   /* month numbers, never AddMonths at the calendar's ends */
                        if (mi < from.Year * 12 + from.Month - 1) break;   /* newest first: the rest are older (one month of slack for lines written late) */
                        if (to != DateTime.MaxValue && mi > to.Year * 12 + to.Month + 1) continue;
                        var lines = File.ReadAllLines(f);
                        for (int i = lines.Length - 1; i >= 0 && !stop; i--)
                        {
                            var c = lines[i].Split(','); if (c.Length < 5) continue; DateTime t;
                            if (!DateTime.TryParseExact(c[0], "yyyy-MM-ddTHH", ci, DateTimeStyles.None, out t) || t < from || t > to) continue;
                            string name = c.Length >= 6 ? Unesc(c[1]) : c[1];
                            if (app != "" && name.IndexOf(app, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            double cpu = Num(c[2]), mem = Num(c[3]), min = Num(c[4]), cmin = c.Length >= 6 ? Num(c[5]) : double.IsNaN(cpu) ? 0 : min;
                            if (double.IsNaN(min)) min = 0; if (double.IsNaN(cmin) || double.IsNaN(cpu)) cmin = 0;
                            string key = c[0] + "\n" + name; Row r;
                            if (!by.TryGetValue(key, out r))
                            {
                                if (by.Count >= ReadCap) { truncated = true; if (t < oldest) stop = true; continue; }   /* full: an older hour ends the read */
                                by[key] = r = new Row { T = t, Name = name, Mem = double.NaN }; if (t < oldest) oldest = t;
                            }
                            r.CpuSum += cpu * cmin; r.CpuMin += cmin; r.Min += min; if (!double.IsNaN(mem) && (double.IsNaN(r.Mem) || mem > r.Mem)) r.Mem = mem;
                        }
                    }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("app history read: " + e.Message); }
            return by.Values.OrderBy(r => r.T).ThenByDescending(r => r.CpuMin > 0 ? r.CpuSum / r.CpuMin : -1).ThenBy(r => r.Name, StringComparer.Ordinal)
                .Select(r => new[] { r.T.ToString("yyyy-MM-ddTHH", ci), r.Name, r.CpuMin > 0 ? (r.CpuSum / r.CpuMin).ToString("0.#", ci) : "", double.IsNaN(r.Mem) ? "" : r.Mem.ToString("0", ci), r.Min.ToString("0", ci), r.CpuMin.ToString("0", ci) }).ToList();
        }
        public static void Prune()
        {
            try
            {
                if (!ClockGuard.Good) return;
                int cut = DateTime.Today.Year * 12 + DateTime.Today.Month - 12;   /* month numbers: a file named 9999-12 is no overflow */
                foreach (var f in Directory.Exists(Ledger.Dir) ? Directory.GetFiles(Ledger.Dir, "apps-????-??.csv") : new string[0]) { DateTime m; if (DateTime.TryParseExact(Path.GetFileName(f).Substring(5, 7), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out m) && m.Year * 12 + m.Month + 1 <= cut) File.Delete(f); }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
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
        // 21 Dec (Tomas 7): a note follows its incident to the new number
        internal static void Renumber(Func<long, DateTime, long> newId)
        {
            var all = Store.Read("incident-notes.txt"); bool any = false;
            foreach (var r in all) { long id; DateTime t; if (r.Length < 4 || !long.TryParse(r[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || !DateTime.TryParseExact(r[1], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue; long n = newId(id, t.AddMinutes(1)); if (n != id) { r[0] = n.ToString(CultureInfo.InvariantCulture); any = true; } }
            if (any) Store.Write("incident-notes.txt", all);
        }
    }

    // ================================================================== evidence for the ISP report: the record behind the test
    static class IspEvidence
    {
        // the network this PC was on in the last minutes before then; "" when the minutes don't say
        static string NetAt(DateTime t) { var d = History.Load(t.Date); double s = t.TimeOfDay.TotalSeconds; string r = ""; for (int i = 0; i < d.M.Count && i < d.Net.Count; i++) { if (d.M[i][0] > s) break; if (s - d.M[i][0] <= 600 && d.Net[i] != "" && d.Net[i] != "offline") r = d.Net[i]; } return r; }
        internal static List<Outages.O> OnNet(List<Outages.O> l, string key, Func<DateTime, string> netAt) { return key == "" || key == "offline" ? l : l.Where(o => { string n = netAt(o.From); return n == "" || n == key; }).ToList(); }
        public static List<string[]> IspRows()
        {
            var rows = new List<string[]>();
            // 22 Dec (numbers): real outages only, as the outage log judges them (not a router that fell silent, sleep or a cable pulled
            // out) and with their own length - an incident can hold a busy PC too, and be longer than the internet's part
            string here = Brain.NetKey ?? ""; var outs = OnNet(Outages.Last(null, 30), here, NetAt);   /* 1 Jan 2027: of this network only - a hotel's line isn't this provider's */
            var pass = Passport.Months(2);
            if (outs.Count == 0 && pass.Count == 0) return rows;
            bool one = here != "" && here != "offline"; rows.Add(new[] { "-1", "YOUR RECORD · LAST 30 DAYS", "measured on this PC every minute, kept with the seconds around each problem", "", "h" });
            if (outs.Count > 0)
            {
                var longest = outs.Where(o => !o.EndUnseen).OrderByDescending(o => o.Len).FirstOrDefault();
                rows.Add(new[] { longest != null && longest.Len.TotalMinutes >= 1 || outs.Count > 3 ? "2" : "1", "Internet outages", outs.Count + " in 30 days" + (longest == null ? "" : " · longest " + (longest.Len.TotalMinutes < 1 ? Math.Max(1, (int)longest.Len.TotalSeconds) + " s" : (int)Math.Round(longest.Len.TotalMinutes) + " min") + " on " + longest.From.ToString("d MMM HH:mm", CultureInfo.InvariantCulture)), "This PC still had its network, and the internet stopped answering." + (one ? " Counted on this network only." : " Counted over every network this PC was on.") + " History lists each one.", "h" });
            }
            foreach (var p in pass.Take(2))
                rows.Add(new[] { "3", "Month " + p["month"] + (Convert.ToString(p["network"], CultureInfo.InvariantCulture) != "" ? " · " + p["network"] : ""), "internet " + p["internet_ms"] + " ms (slow 5%: " + p["internet_slow_5pct_ms"] + " ms) · loss " + p["loss_pct"] + "% · " + p["hours_measured"] + " h measured" + Minutes(p), "", "h" });
            return rows;
        }
        // the provider's sum: the line's own minutes, and from how many days when some were counted the old way (never the PC's)
        internal static string Minutes(Dictionary<string, object> p)
        {
            if (!(p["problem_minutes"] is double)) return "";
            double n = (double)p["problem_minutes"], from = (double)p["problem_minutes_from_days"], all = (double)p["days_measured"];
            return " · " + n.ToString("0", CultureInfo.InvariantCulture) + (n == 1 ? " minute" : " minutes") + " of trouble past the router" + (from < all ? " (counted on " + from.ToString("0", CultureInfo.InvariantCulture) + " of " + all.ToString("0", CultureInfo.InvariantCulture) + " days)" : "");
        }
    }
}
