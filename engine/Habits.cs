// AdeeboMeter without a window - the device in depth, over time: every five minutes a line, what is usual at each hour of the day, how a stretch of time was,
// and what was going on at one moment. What nobody measured stays unknown.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    static class Habits
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static readonly Book book = new Book("vitals", () => Path.Combine(Cfg.DataDir, "history"), 2016, false); public const int Step = 5, Days = 14, Least = 3;
        internal sealed class Row { public DateTime Utc; public double[] V; public string Busy = "", Big = "", Writer = ""; }
        static readonly object k = new object(); static double[] sum = new double[Vital.All.Length]; static int[] n = new int[Vital.All.Length]; static long slot = -1; static double[] last; public static double[] Last { get { lock (k) return last; } } public static double LastAt = double.NaN;
        internal static void ResetForTest() { lock (k) { book.Forget(); sum = new double[Vital.All.Length]; n = new int[Vital.All.Length]; slot = -1; last = null; usual = null; } }
        // one look: kept for "now", and in the five minutes it belongs to. True: a line was just written
        public static bool Take(double[] v, List<Prog> who)
        {
            double up = Clocks.Up(); long s = (long)(up / 60 / Step); bool wrote = false; double[] mean = null; lock (k) { if (slot >= 0 && s != slot && n.Any(z => z > 0)) { mean = new double[v.Length]; for (int i = 0; i < v.Length; i++) mean[i] = n[i] > 0 ? sum[i] / n[i] : double.NaN; } if (s != slot) { Array.Clear(sum, 0, sum.Length); Array.Clear(n, 0, n.Length); } if (mean != null) wrote = true; }
            if (wrote && Cfg.History) book.Add(Line(slot * Step * 60.0, Clocks.Utc(), Clocks.Set, mean, who)); lock (k) { slot = s; last = v; LastAt = up; for (int i = 0; i < v.Length; i++) if (!double.IsNaN(v[i])) { sum[i] += v[i]; n[i]++; } } return wrote;
        }
        static string Safe(string s) { return s.Replace(',', ' ').Replace(';', ' ').Replace('|', ' ').Replace(':', ' '); }
        internal static string Line(double up, DateTime utc, bool set, double[] v, List<Prog> who)
        {
            var a = who.OrderByDescending(p => p.Cpu).FirstOrDefault(); var b = who.OrderByDescending(p => p.Mb).FirstOrDefault(); var w = who.Where(p => p.WroteNow >= 0.1).OrderByDescending(p => p.WroteNow).FirstOrDefault(); Func<Prog, double, string> f = (p, z) => p == null || z < 1 ? "" : Safe(p.Name) + ":" + z.ToString("0", C);
            return (Runs.Me == null ? 0 : Runs.Me.N).ToString(C) + "," + up.ToString("0", C) + "," + utc.ToString("yyyy-MM-ddTHH:mm:ssZ", C) + "," + (set ? "1" : "0") + "," + string.Join(";", v.Select(z => double.IsNaN(z) ? "" : z.ToString("0.##", C))) + "|" + f(a, a == null ? 0 : a.Cpu) + "|" + f(b, b == null ? 0 : b.Mb) + "|" + f(w, w == null ? 0 : w.WroteNow);
        }
        internal static Row Of(string s)
        {
            var c = s.Split(new[] { ',' }, 5); int run; double up; DateTime w; if (c.Length < 5 || !int.TryParse(c[0], NumberStyles.None, C, out run) || !double.TryParse(c[1], NumberStyles.Float, C, out up) || !DateTime.TryParseExact(c[2], "yyyy-MM-ddTHH:mm:ssZ", C, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out w)) return null;
            var p = c[4].Split('|'); var v = p[0].Split(';'); var r = new Row { V = new double[Vital.All.Length], Busy = p.Length > 1 ? p[1] : "", Big = p.Length > 2 ? p[2] : "", Writer = p.Length > 3 ? p[3] : "" }; for (int i = 0; i < r.V.Length; i++) { double z; r.V[i] = i < v.Length && double.TryParse(v[i], NumberStyles.Float, C, out z) ? z : double.NaN; } bool sure = true; if (c[3] == "1") r.Utc = w; else r.Utc = Runs.TimeOf(run, up, w, out sure); return sure ? r : null;   /* a line whose time nobody knows belongs nowhere */
        }
        internal static List<Row> Between(DateTime a, DateTime b)
        {
            var f = book.Files(); var begins = f.Select(x => { var l = book.First(x); var m = l == null ? null : Of(l.Value.Value); return m == null ? DateTime.MinValue : m.Utc; }).ToList(); var r = new List<Row>(); for (int i = 0; i < f.Count; i++) { if (i + 1 < f.Count && begins[i + 1] != DateTime.MinValue && begins[i + 1] < a.AddHours(-1) || begins[i] > b.AddHours(1)) continue; foreach (var l in book.Of(f[i])) { var m = Of(l.Value); if (m != null && m.Utc >= a && m.Utc < b) r.Add(m); } } return r.OrderBy(m => m.Utc).ToList();
        }
        public static void Tidy() { book.Tidy(Math.Max(13, Cfg.HistoryDays / 7) + 2, f => false); }

        // ---------- what is usual here at this hour: the middle of the same hour (and the one before and after) on the last 14 days, once there are three of them
        internal sealed class Normal { public double Mid = double.NaN, High = double.NaN; public int Days; } static Normal[,] usual; static double usualAt = double.NaN;
        internal static Normal[,] Learn(List<Row> rows)
        {
            var r = new Normal[Vital.All.Length, 24]; var by = rows.Select(z => { var t = z.Utc.ToLocalTime(); return new { t.Hour, Day = t.Date, z.V }; }).GroupBy(z => z.Hour).ToDictionary(q => q.Key, q => q.ToList()); for (int h = 0; h < 24; h++)
            {
                var near = new[] { (h + 23) % 24, h, (h + 1) % 24 }.Where(by.ContainsKey).SelectMany(x => by[x]).ToList(); for (int i = 0; i < Vital.All.Length; i++) { var l = near.Where(z => !double.IsNaN(z.V[i])).ToList(); int d = l.Select(z => z.Day).Distinct().Count(); var o = new Normal { Days = d }; if (d >= Least && l.Count >= 24) { var s = l.Select(z => z.V[i]).OrderBy(z => z).ToList(); o.Mid = s[s.Count / 2]; o.High = s[(int)(s.Count * 0.95)]; } r[i, h] = o; }
            } return r;
        }
        internal static Normal Usual(int i) { lock (k) { double up = Clocks.Up(); if (usual == null || double.IsNaN(usualAt) || up - usualAt > 3600) { usual = Learn(Between(Clocks.Utc().AddDays(-Days), Clocks.Utc())); usualAt = up; } return usual[i, Clocks.Utc().ToLocalTime().Hour]; } }
        // how far from usual something has to be before it is worth a word. The rest just moves about
        static readonly Dictionary<string, double> far = new Dictionary<string, double> { { "heat", 10 }, { "processor", 30 }, { "memory", 15 }, { "wait_disk", 15 }, { "wait_memory", 10 }, { "watts", 2 }, { "disk_write", 30 }, { "fan", 1500 }, { "volts", 0.2 }, { "swap", 200 } };
        internal static bool Odd(int i, double v, Normal u) { double by; return u != null && !double.IsNaN(u.Mid) && !double.IsNaN(v) && far.TryGetValue(Vital.All[i].Key, out by) && (Vital.All[i].Key == "volts" ? u.Mid - v >= by : v - u.Mid >= by && v > u.High + by / 3); }
        internal static string Than(int i, double v, Normal u) { return Vital.All[i].Say(v) + ", usually " + Vital.All[i].Say(u.Mid) + " at this hour"; }
    }

    // looks every half minute, learns, and says what needs someone. A thing is said when it lasts, not at its first moment
    static class Inside
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static readonly ManualResetEvent stop = new ManualResetEvent(false); static readonly Troubles troubles = new Troubles("inside.txt"); static readonly Dictionary<string, int> lasts = new Dictionary<string, int>(StringComparer.Ordinal); static double kills = double.NaN; static readonly Dictionary<string, double> bestLink = new Dictionary<string, double>(StringComparer.Ordinal), told = new Dictionary<string, double>(StringComparer.Ordinal);
        internal static void ResetForTest() { troubles.Forget(z => true); lasts.Clear(); kills = double.NaN; bestLink.Clear(); told.Clear(); }
        public static void Start(Engine m)
        {
            if (!Cfg.Deep) return; troubles.Load(); new Thread(() => { if (stop.WaitOne(15000)) return; int go = 0; do try { double t = Clocks.Up(); string i, ap; lock (m.L) { i = m.Gone == "" ? m.IfaceId ?? "" : ""; ap = m.HasWifi ? m.Ap : ""; } if (go % 2 == 0) Programs.Look(); var v = Vitals.Look(m.Body ?? new Body(), i, ap); if (Habits.Take(v, Programs.Now)) { Home.Look(m); if (go % 200 < 10) Habits.Tidy(); } Judge(v, Programs.Now); go++; } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("inside: " + e); } while (!stop.WaitOne(30000)); }) { IsBackground = true, Name = "inside", Priority = ThreadPriority.BelowNormal }.Start();
        }
        public static void Stop() { stop.Set(); }
        // true once it has been so for that many looks in a row
        static bool Stays(string key, bool so, int looks) { int n; lasts.TryGetValue(key, out n); lasts[key] = so ? n + 1 : 0; return so && n + 1 >= looks; }
        static string By(List<Prog> l, Func<Prog, double> of, Func<double, string> say, double least) { var p = l.OrderByDescending(of).FirstOrDefault(); return p == null || !(of(p) >= least) ? "" : p.Name + " (" + say(of(p)) + ")"; }
        internal static void Judge(double[] v, List<Prog> who)
        {
            Func<string, double> V = n => v[Vital.At(n)]; var h = new HostNow { Looked = true }; var said = new HashSet<string>(); var unknown = new HashSet<string>(); Action<string, bool, bool, int, int, string, string> on = (key, known, so, looks, lv, text, over) => { if (!known) { unknown.Add(key); return; } if (!Stays(key, so, looks) && !(so && troubles.On(key))) return; said.Add(key); h.Wrong.Add(Tuple.Create(lv, text)); troubles.Is(key, "hardware", lv, text, over); };
            Func<double, bool> K = z => !double.IsNaN(z); Func<double, string> pct = z => z.ToString("0", C) + "%", mb = z => z.ToString("0", C) + " MB"; string busy = By(who, p => p.Cpu, pct, 10), big = By(who, p => p.Mb, mb, 50), writer = By(who, p => K(p.WroteNow) ? p.WroteNow : 0, mb, 1);
            on("wait", K(V("wait_disk")), V("wait_disk") > 35, 10, 1, "Programs keep waiting for the drive (" + pct(V("wait_disk")) + " of the time)." + (writer == "" ? "" : " Most is written by " + writer + "."), "The drive keeps up again."); on("swap", K(V("swapping")), V("swapping") > 60, 6, 1, "Memory is short: Linux keeps moving it to the drive and back." + (big == "" ? "" : " Most is used by " + big + "."), "There is enough memory again.");
            on("fan", K(V("fan")) && K(V("heat")), V("fan") < 1 && V("heat") >= 68, 4, 2, "The fan doesn't turn although it is " + V("heat").ToString("0", C) + " °C warm. Check its plug.", "The fan turns again."); on("volts", K(V("volts")), V("volts") < 4.75, 6, 1, "Only " + V("volts").ToString("0.00", C) + " V arrive from the power supply. 5.1 V is right: try another cable or supply.", "The voltage is fine again.");
            on("errors", K(V("net_errors")), V("net_errors") > 20, 10, 1, "The network adapter counts errors all the time (" + V("net_errors").ToString("0", C) + " a minute). With a cable that is mostly the cable or its plug.", "The network adapter counts no more errors."); on("battery", K(V("clock_battery")), V("clock_battery") > 0.3 && V("clock_battery") < 2.3, 10, 1, "The battery of the clock is nearly empty (" + V("clock_battery").ToString("0.0", C) + " V). Without it the time is wrong after a power cut until the internet is there.", "The battery of the clock is fine again.");
            double link = V("link"), best; string ifc = Vitals.Iface; if (K(link) && ifc != "") { bestLink.TryGetValue(ifc, out best); if (link > best) bestLink[ifc] = best = link; on("link", true, link <= best / 5 && link <= 100, 10, 1, "The cable's speed fell from " + best.ToString("0", C) + " to " + link.ToString("0", C) + " Mbit/s. One of its wires or plugs is likely bad.", "The cable has its full speed again."); } else unknown.Add("link");
            foreach (var p in who) { double by = Programs.Growth(p); string key = "grow:" + p.Name; if (by <= 0 || !(by >= 200 || V("memory") >= 60)) continue; said.Add(key); double from = p.Hours[p.Hours.Count - 9]; string t = p.Name + " takes more and more memory: " + mb(from) + " eight hours ago, " + mb(p.Mb) + " now. Starting it again frees it."; h.Wrong.Add(Tuple.Create(1, t)); troubles.Is(key, "hardware", 1, t, p.Name + " no longer grows."); }
            if (K(Vitals.Kills)) { if (K(kills) && Vitals.Kills > kills) Notes.Log("hardware", 2, "Memory ran out, and Linux ended " + (Vitals.Kills - kills == 1 ? "a program" : (Vitals.Kills - kills).ToString("0", C) + " programs") + " to go on." + (big == "" ? "" : " Most was used by " + big + "."), "", ""); kills = Vitals.Kills; }
            // far from usual: news, no trouble. Once in 12 hours for each
            foreach (var key in new[] { "heat", "processor", "wait_disk", "disk_write", "watts", "volts" }) { int i = Vital.At(key); if (!K(v[i])) continue; var u = Habits.Usual(i); if (!Stays("odd:" + key, Habits.Odd(i, v[i], u), 20)) continue; double at; if (told.TryGetValue(key, out at) && Clocks.Up() - at < 43200) continue; told[key] = Clocks.Up(); string by = key == "disk_write" ? writer : key == "volts" ? "" : busy; Notes.Log("hardware", 3, "More than usual, " + Vital.All[i].Words + ": " + Habits.Than(i, v[i], u) + "." + (by == "" ? "" : " Busiest: " + by + "."), "", ""); }
            foreach (var w in Home.Wrong) h.Wrong.Add(w); troubles.Done(key => !said.Contains(key) && !unknown.Contains(key) && !(key.StartsWith("grow:", StringComparison.Ordinal) && who.Any(p => "grow:" + p.Name == key && p.Hours.Count < 9)) && !(lasts.ContainsKey(key) && lasts[key] > 0)); h.At = Clock.Mono; Host.Deep = h;
        }

        // ---------- the questions
        static object N(double v, int d = 1) { return double.IsNaN(v) || double.IsInfinity(v) ? null : (object)Math.Round(v, d); }
        static Dictionary<string, object> Map(params object[] a) { var d = new Dictionary<string, object>(); for (int i = 0; i < a.Length; i += 2) d[(string)a[i]] = a[i + 1]; return d; }
        const string Not = "Not measured yet: that takes a minute after the start.", Off = "Looking deeper into the device is off in the settings (deep_checks).";
        internal static Dictionary<string, object> Now()
        {
            var v = Habits.Last; if (v == null || Clocks.Up() - Habits.LastAt > 300) return Map("summary", Cfg.Deep ? Not : Off, "readings", new List<object>()); var l = new List<object>(); var odd = new List<string>(); for (int i = 0; i < v.Length; i++) { if (double.IsNaN(v[i])) continue; var q = Vital.All[i]; var u = Habits.Usual(i); bool far = Habits.Odd(i, v[i], u); if (far) odd.Add(q.Words + " " + Habits.Than(i, v[i], u)); l.Add(Map("name", q.Key, "what", q.Words, "value", N(v[i], 2), "unit", q.Unit.Trim(), "says", q.Say(v[i]), "usual", N(u.Mid, 2), "unusual", far, "days_learned", (double)u.Days)); }
            Func<string, string> S = k0 => { int i = Vital.At(k0); return double.IsNaN(v[i]) ? "" : Vital.All[i].Words + " " + Vital.All[i].Say(v[i]); }; string all = string.Join(", ", new[] { S("heat"), S("fan"), S("processor"), S("memory"), S("watts"), S("volts") }.Where(z => z != "")); bool learned = !double.IsNaN(Habits.Usual(Vital.At("processor")).Mid);
            return Map("summary", odd.Count > 0 ? "Not as usual: " + string.Join("; ", odd) + "." : all == "" ? Not : char.ToUpperInvariant(all[0]) + all.Substring(1) + "." + (learned ? " That is as usual at this hour." : " What is usual here is known after " + Habits.Least + " days."), "measured_seconds_ago", N(Clocks.Up() - Habits.LastAt, 0), "readings", l, "cores_pct", Vitals.Cores.Select(z => N(z, 0)).ToList(), "drive", Vitals.Disk, "drive_is", Vitals.Card, "adapter", Vitals.Iface, "programs_ended_for_memory", N(Vitals.Kills, 0));
        }
        internal static Dictionary<string, object> Trend(string what, DateTime a, DateTime b, string words, out string bad)
        {
            bad = ""; int i = Vital.At(what); if (i < 0) { bad = "\"what\" can be " + string.Join(", ", Vital.All.Select(z => z.Key)) + "."; return null; } var q = Vital.All[i]; DateTime ua = a.ToUniversalTime(), ub = b.ToUniversalTime(); var rows = Habits.Between(ua - (ub - ua), ub).Where(r => !double.IsNaN(r.V[i])).ToList(); var l = rows.Where(r => r.Utc >= ua).ToList(); var old = rows.Where(r => r.Utc < ua).ToList(); bool hours = (b - a).TotalHours <= 49;
            var parts = l.GroupBy(r => { var t = r.Utc.ToLocalTime(); return hours ? t.Date.AddHours(t.Hour) : t.Date; }).OrderBy(z => z.Key).Select(z => (object)Map("from", z.Key.ToString(hours ? "yyyy-MM-dd HH:mm" : "yyyy-MM-dd", C), "average", N(z.Average(r => r.V[i]), 2), "least", N(z.Min(r => r.V[i]), 2), "most", N(z.Max(r => r.V[i]), 2), "minutes", (double)z.Count() * Habits.Step)).ToList(); if (l.Count == 0) return Map("summary", "Nothing was measured " + words + ".", "what", q.Words, "parts", parts);
            double av = l.Average(r => r.V[i]); var top = l.OrderByDescending(r => r.V[i]).First(); var low = l.OrderBy(r => r.V[i]).First(); double was = old.Count >= Math.Max(6, l.Count / 3) ? old.Average(r => r.V[i]) : double.NaN; string s = char.ToUpperInvariant(q.Words[0]) + q.Words.Substring(1) + " " + words + ": " + q.Say(av) + " on average, at most " + q.Say(top.V[i]) + " (" + top.Utc.ToLocalTime().ToString(hours ? "HH:mm" : "ddd HH:mm", C) + ")."; if (!double.IsNaN(was)) { double by = av - was, lim = Math.Max(Math.Abs(was) * 0.1, q.Digits == 2 ? 0.05 : q.Digits == 1 ? 0.5 : 1); s += Math.Abs(by) < lim ? " About as before." : " Before that it was " + q.Say(was) + "."; }
            return Map("summary", s, "what", q.Words, "unit", q.Unit.Trim(), "average", N(av, 2), "most", N(top.V[i], 2), "most_at", top.Utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", C), "least", N(low.V[i], 2), "average_before", N(was, 2), "measured_minutes", (double)l.Count * Habits.Step, "each_part_is", hours ? "an hour" : "a day", "parts", parts);
        }
        // what was going on at one moment: the readings against the hour before, who was busy, what was written down around it
        internal static Dictionary<string, object> Moment(DateTime at)
        {
            var u = at.ToUniversalTime(); var rows = Habits.Between(u.AddMinutes(-75), u.AddMinutes(10)); var here = rows.OrderBy(r => Math.Abs((r.Utc.AddMinutes(2.5) - u).TotalMinutes)).FirstOrDefault(r => Math.Abs((r.Utc.AddMinutes(2.5) - u).TotalMinutes) <= 7.6); var before = rows.Where(r => here != null && r.Utc < here.Utc.AddMinutes(-6)).ToList(); var ev = Ledger.After(Ledger.Before(u.AddMinutes(-15)), true).TakeWhile(e => e.Utc < u.AddHours(2)).Where(e => e.Kind != "cause" && e.Kind != "verdict" && e.Utc >= u.AddMinutes(-15) && e.Utc <= u.AddMinutes(15)).Take(20).ToList();
            string t = at.ToString("yyyy-MM-dd HH:mm", C); var list = ev.Select(e => (object)Map("time", e.Utc.ToLocalTime().ToString("HH:mm", C), "level", (double)e.Lv, "what", e.Text)).ToList(); if (here == null) return Map("summary", "The device itself wasn't measured at " + t + "." + (ev.Count > 0 ? " Written down around it: " + ev[0].Text : ""), "readings", new List<object>(), "events", list);
            var diff = new List<Tuple<double, string>>(); var l = new List<object>(); for (int i = 0; i < here.V.Length; i++) { double v = here.V[i]; if (double.IsNaN(v)) continue; var b = before.Where(r => !double.IsNaN(r.V[i])).Select(r => r.V[i]).OrderBy(z => z).ToList(); double m = b.Count >= 3 ? b[b.Count / 2] : double.NaN; var q = Vital.All[i]; l.Add(Map("name", q.Key, "what", q.Words, "says", q.Say(v), "value", N(v, 2), "hour_before", N(m, 2))); double lim; if (!double.IsNaN(m) && step.TryGetValue(q.Key, out lim) && Math.Abs(v - m) >= lim) diff.Add(Tuple.Create(Math.Abs(v - m) / lim, q.Words + " " + q.Say(v) + " (before: " + q.Say(m) + ")")); }
            string who = string.Join(", ", new[] { Read(here.Busy, "busiest: ", "%"), Read(here.Big, "most memory: ", " MB"), Read(here.Writer, "wrote most: ", " MB") }.Where(z => z != "")); string s = "At " + t + ": " + (diff.Count == 0 ? before.Count < 3 ? "there is no hour before it to compare with" : "nothing was different from the hour before" : string.Join(", ", diff.OrderByDescending(z => z.Item1).Take(4).Select(z => z.Item2))) + "." + (who == "" ? "" : " " + char.ToUpperInvariant(who[0]) + who.Substring(1) + ".") + (ev.Count > 0 ? " Written down then: " + ev.OrderBy(e => e.Lv == 2 ? 0 : e.Lv == 1 ? 1 : 2).First().Text : "");
            return Map("summary", s, "readings", l, "busiest", here.Busy, "most_memory", here.Big, "wrote_most", here.Writer, "events", list);
        }
        static readonly Dictionary<string, double> step = new Dictionary<string, double> { { "heat", 6 }, { "fan", 1000 }, { "processor", 20 }, { "busiest_core", 40 }, { "clock_pct", 25 }, { "wait_processor", 10 }, { "wait_memory", 5 }, { "wait_disk", 10 }, { "memory", 8 }, { "swap", 100 }, { "swapping", 20 }, { "volts", 0.15 }, { "watts", 1.5 }, { "low_power", 10 }, { "slowed", 10 }, { "disk_read", 100 }, { "disk_write", 50 }, { "disk_ms", 30 }, { "disk_busy", 30 }, { "net_errors", 10 }, { "net_drops", 50 }, { "link", 100 }, { "roams", 2 } };
        static string Read(string s, string pre, string unit) { int i = s.LastIndexOf(':'); return i < 1 ? "" : pre + s.Substring(0, i) + " " + s.Substring(i + 1) + unit; }
        internal static Dictionary<string, object> Who()
        {
            var l = Programs.Now; if (l.Count == 0) return Map("summary", Cfg.Deep ? Not : Off, "programs", new List<object>()); var starts = Host.StartsOf; var show = l.OrderByDescending(p => p.Mb).Take(25).Concat(l.OrderByDescending(p => p.Cpu).Take(10)).Concat(l.Where(p => p.Kind == "service").OrderByDescending(p => p.Mb).Take(40)).Concat(l.Where(p => p.Kind == "container").Take(30)).Distinct().ToList(); string busy = By(l, p => p.Cpu, z => z.ToString("0", C) + "%", 1), big = By(l, p => p.Mb, z => z.ToString("0", C) + " MB", 1), w = By(l, p => double.IsNaN(p.WroteToday) ? 0 : p.WroteToday, z => z.ToString("0", C) + " MB today", 1); var grow = l.Where(p => Programs.Growth(p) > 0).Select(p => p.Name).ToList();
            return Map("summary", "Most memory: " + (big == "" ? "nobody much" : big) + ". Busiest: " + (busy == "" ? "nobody" : busy) + "." + (w == "" ? "" : " Wrote most: " + w + ".") + (grow.Count > 0 ? " Growing all the time: " + string.Join(", ", grow) + "." : ""),
                "programs", show.Select(p => { long n; bool have = p.Kind == "service" & starts.TryGetValue(p.Name + ".service", out n); return (object)Map("name", p.Name, "kind", p.Kind, "main_program", p.Main, "processor_pct", N(p.Cpu), "memory_mb", N(p.Mb, 0), "written_today_mb", N(p.WroteToday, 0), "processes", (double)p.Count, "running_since", p.Since == DateTime.MinValue ? null : p.Since.ToString("yyyy-MM-dd HH:mm", C), "restarted_by_the_system", have ? (object)(double)n : null, "grows", Programs.Growth(p) > 0); }).ToList());
        }
    }
}
