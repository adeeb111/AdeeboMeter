// AdeeboMeter - My Machines, compared: what one computer can't know alone. Was it this one, or the whole home? Each machine sends its last two
// days in quarters of an hour (only the time it was on this network); here they are laid side by side. A machine nobody else watched beside
// gets no blame and no excuse: then it's said that it can't be told. Pure rules: no clock, no files, no network.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    static class Together
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; public const int Quarter = 15, PerDay = 96, SendDays = 2, ShowDays = 7;
        public static readonly string[] Nums = { "disk", "free", "mem", "cpu", "heat", "net", "gb" };   /* a day in numbers: disk used %, free GB, memory % (average), processor % (average), heat (highest), internet delay (middle), GB moved. Add only at the end: the collector keeps them in this order */
        public static readonly string[] Facts = { "cpu", "mem", "ram", "disk", "free", "heat", "net", "gw", "loss", "wifi", "updates", "restart", "up", "outages", "out_min" };
        // one minute as both systems keep it
        public sealed class Min { public DateTime Utc; public double Cpu, Mem, Down, Gw, Net, Loss, MbDown, MbUp; public bool Home; }
        static double Mid(IEnumerable<double> v) { var l = v.Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList(); return l.Count == 0 ? double.NaN : l[l.Count / 2]; }
        static DateTime Floor(DateTime utc) { return new DateTime(utc.Ticks - utc.Ticks % TimeSpan.FromMinutes(Quarter).Ticks, DateTimeKind.Utc); }

        // ---------- what a machine sends: one sign for each quarter. '.' not watched, or not at home; / a minute or two weren't good (no trouble, and no witness that all was well); 0 fine, 1 slow or losing, 2 out. load: how much it downloaded for three minutes or more, a third of a doubling a step - so the machines can be held against each other
        public static Dictionary<string, object> Strip(List<Min> all, DateTime now)
        {
            DateTime from = Floor(now).AddMinutes(Quarter - SendDays * 1440); int n = SendDays * PerDay; var l = all.Where(m => m.Home && m.Utc >= from && m.Utc < from.AddMinutes(n * Quarter)).ToList(); double net0 = Mid(l.Select(m => m.Net)), gw0 = Mid(l.Select(m => m.Gw)); StringBuilder a = new StringBuilder(), b = new StringBuilder(), c = new StringBuilder(); var by = l.ToLookup(m => (int)((m.Utc - from).TotalMinutes / Quarter));
            for (int i = 0; i < n; i++)
            {
                var q = by[i].ToList(); a.Append(Sign(q.Where(m => !double.IsNaN(m.Net) || m.Loss > 0).Select(m => double.IsNaN(m.Net) ? 2 : m.Loss >= 20 || m.Net > Math.Max(net0 * 3, net0 + 80) ? 1 : 0).ToList()));
                b.Append(double.IsNaN(gw0) ? '.' : Sign(q.Where(m => !double.IsNaN(m.Gw) || double.IsNaN(m.Net) && m.Loss > 0).Select(m => double.IsNaN(m.Gw) ? 2 : m.Gw > Math.Max(gw0 * 4, gw0 + 40) ? 1 : 0).ToList())); c.Append(Step(q.Select(m => double.IsNaN(m.Down) ? 0 : m.Down).OrderByDescending(v => v).Skip(2).FirstOrDefault()));
            }
            return Report1.Map("from", Report1.At(from), "net", a.ToString(), "gw", b.ToString(), "load", c.ToString());
        }
        // three minutes out make it out; one, or three slow ones, make it slow. Fewer than three minutes watched say nothing
        static char Sign(List<int> m) { int o = m.Count(x => x == 2), s = m.Count(x => x == 1); return m.Count < 3 ? '.' : o >= 3 ? '2' : o >= 1 || s >= 3 ? '1' : s > 0 ? '/' : '0'; }
        const string Steps = "0123456789abcdefghijklmnopqrstuvwxyz", Signals = "./012"; const int Much = 10;   /* 10 Mbit/s: below it nobody fills a line */
        static char Step(double mbit) { return Steps[!(mbit > 1) ? 0 : Math.Min(Steps.Length - 1, (int)Math.Round(3 * Math.Log(mbit, 2)))]; }
        // the last days in numbers. disk and free are only known for today
        public static List<object> Days(List<Min> all, DateTime today, double disk, double free, Func<DateTime, double> heat)
        {
            var r = new List<object>(); for (int i = Report1.Days - 1; i >= 0; i--) { var d = today.AddDays(-i); var l = all.Where(m => m.Utc.ToLocalTime().Date == d).ToList(); if (l.Count < 30 && i > 0) continue; double gb = l.Sum(m => (double.IsNaN(m.MbDown) ? 0 : m.MbDown) + (double.IsNaN(m.MbUp) ? 0 : m.MbUp)) / 1000; var mem = l.Where(m => !double.IsNaN(m.Mem)).ToList(); var cpu = l.Where(m => !double.IsNaN(m.Cpu)).ToList(); r.Add(Report1.Map("d", d.ToString("yyyy-MM-dd", C), "v", new[] { i == 0 ? disk : double.NaN, i == 0 ? free : double.NaN, mem.Count == 0 ? double.NaN : mem.Average(m => m.Mem), cpu.Count == 0 ? double.NaN : cpu.Average(m => m.Cpu), heat(d), Mid(l.Where(m => m.Home).Select(m => m.Home ? m.Net : double.NaN)), l.Count == 0 ? double.NaN : gb }.Select(v => Report1.Num(v)).ToList())); } return r;
        }
        internal static Dictionary<string, object> CleanStrip(object s) { var from = Report1.Time(Report1.S(s, "from")); int n = SendDays * PerDay; Func<string, string, string> w = (k, ok) => { string v = Report1.S(s, k); return v.Length == n && v.All(c => ok.IndexOf(c) >= 0) ? v : new string(ok[0], n); }; return from == DateTime.MinValue || from != Floor(from) ? null : Report1.Map("from", Report1.At(from), "net", w("net", Signals), "gw", w("gw", Signals), "load", w("load", Steps)); }
        internal static List<object> CleanDays(List<object> l) { DateTime day; return l.Take(Report1.Days).Where(d => DateTime.TryParseExact(Report1.S(d, "d"), "yyyy-MM-dd", C, DateTimeStyles.None, out day)).Select(d => { var v = Report1.L(d, "v"); return (object)Report1.Map("d", Report1.S(d, "d"), "v", Enumerable.Range(0, Nums.Length).Select(i => i < v.Count && v[i] is double && Math.Abs((double)v[i]) < 1e6 ? v[i] : null).ToList()); }).ToList(); }
        internal static Dictionary<string, object> CleanFacts(object f) { var r = new Dictionary<string, object>(); foreach (var k in Facts) { double v = Report1.N(f, k); if (!double.IsNaN(v) && Math.Abs(v) < 1e7) r[k] = v; } return r; }

        // ---------- the page: one machine's signs from a time on
        public static string Signs(object m, string key, DateTime from, int n)
        {
            var s = Report1.Get(m, "strip"); var t = Report1.Time(Report1.S(s, "from")); string v = Report1.S(s, key); if (t == DateTime.MinValue || v == "") return new string('.', n); int at = (int)Math.Round((from - t).TotalMinutes / Quarter); var b = new StringBuilder(n); for (int i = 0; i < n; i++) b.Append(at + i >= 0 && at + i < v.Length ? v[at + i] : '.'); return b.ToString();
        }
        public static DateTime From(DateTime now, int hours) { return Floor(now).AddMinutes(Quarter - hours * 60); }
        public sealed class Found { public DateTime A, B; public int Lv; public string Kind = "", Who = "", Than = "", Form = ""; public object[] Args = new object[0]; public string Say(Func<string, object[], string> f) { return f(Form, Args); } }
        static bool Dim(char c) { return c == '.' || c == '/'; }
        static bool Bad(char c) { return c == '1' || c == '2'; }
        // what went wrong in these hours, and whose it was: newest first
        public static List<Found> Look(List<object> machines, DateTime now, int hours)
        {
            var from = From(now, hours); int n = hours * 60 / Quarter; var ms = machines.Select(m => new { Name = Report1.S(m, "name"), Net = Signs(m, "net", from, n), Gw = Signs(m, "gw", from, n), Load = Signs(m, "load", from, n) }).Where(m => m.Net.Any(c => c != '.')).ToList(); var r = new List<Found>(); Found on = null; int last = -9, cap = ms.Count == 0 ? 0 : ms.Max(m => m.Load.Max(c => Steps.IndexOf(c)));
            for (int i = 0; i < n; i++)
            {
                // the clocks of two machines differ, and a trouble can lie across an edge: who was in trouble a quarter before or after is no witness that all was well
                Func<string, bool> near = s => i > 0 && Bad(s[i - 1]) || i + 1 < n && Bad(s[i + 1]); var bad = ms.Where(m => Bad(m.Net[i])).ToList(); if (bad.Count == 0) continue; bool outage = bad.Any(m => m.Net[i] == '2');
                // one that lost a minute or two in the same quarter: a short outage looks like that when it lies across two minutes. It is a witness only against a longer one, or when just the other's way to the router was bad
                Func<char, char, bool> well = (net, gw) => net == '0' || net == '/' && (outage || gw == '0' && bad.All(m => Bad(m.Gw[i]))); var fine = ms.Where(m => well(m.Net[i], m.Gw[i]) && !near(m.Net)).ToList(); var also = ms.Where(m => !Bad(m.Net[i]) && m.Net[i] != '.' && !fine.Contains(m)).ToList(); string kind, who = string.Join(", ", bad.Select(m => m.Name)), than = "";
                if (fine.Count > 0) { kind = bad.Count > 1 ? "some" : Bad(bad[0].Gw[i]) ? "link" : "one"; than = string.Join(", ", fine.Select(m => m.Name)); }
                else if (bad.Count + also.Count < 2) kind = "alone";
                else
                {
                    // the router first: one saw it fail and nobody saw it well. Nobody could look at it: then it isn't said whose it was. Only then who filled the line, against the most any machine here ever got through it
                    bool router = bad.Any(m => Bad(m.Gw[i])) && bad.All(m => m.Gw[i] != '0'), blind = bad.All(m => Dim(m.Gw[i])); var busy = ms.OrderByDescending(m => Steps.IndexOf(m.Load[i])).First(); int most = Steps.IndexOf(busy.Load[i]);
                    kind = router ? "router" : !outage && most >= Much && most >= cap - 2 ? "full" : blind ? "unsure" : "home"; who = kind == "full" ? busy.Name : "";
                }
                var a = from.AddMinutes(i * Quarter); if (on != null && on.Kind == kind && on.Who == who && i - last <= 2) { on.B = a.AddMinutes(Quarter); if (outage) on.Lv = 2; } else { on = new Found { A = a, B = a.AddMinutes(Quarter), Kind = kind, Who = who, Than = than, Lv = outage ? 2 : 1 }; r.Add(on); } last = i;
            }
            foreach (var f in r) { f.Args = new object[] { f.Who, f.Than }; f.Form = f.Kind == "home" ? f.Lv == 2 ? "The internet was out for the whole home." : "The internet was slow or cut out briefly for the whole home." : f.Kind == "router" ? "Your router was the trouble: no machine got through to it well." : f.Kind == "full" ? "The whole home got slow while {0} was downloading a lot. That can fill the line." : f.Kind == "unsure" ? "The whole home had trouble. No machine could check the router, so it was the router or your provider." : f.Kind == "link" ? "The connection between {0} and the router was bad. Your internet was fine: {1} had no trouble." : f.Kind == "one" ? "Only {0} had trouble. At the same time {1} had none, so it wasn't your internet." : f.Kind == "some" ? "{0} had trouble while {1} had none, so it wasn't your internet." : "{0} had trouble. No other machine was watching then, so it can't be told whose it was."; } r.Reverse(); return r;
        }
        // how often the internet itself was out, and slow, for everybody. Times, not minutes: a quarter with three minutes out isn't fifteen minutes out
        public static void Home(List<Found> l, out int outs, out int slows) { outs = l.Count(f => (f.Kind == "home" || f.Kind == "unsure") && f.Lv == 2); slows = l.Count(f => (f.Kind == "home" || f.Kind == "unsure") && f.Lv == 1 || f.Kind == "full"); }
        // the same trouble of the same machine once, the newest; how often it came is said beside it
        public static List<KeyValuePair<Found, int>> Once(List<Found> l) { return l.GroupBy(f => f.Kind + "|" + f.Who + "|" + f.Lv).Select(q => new KeyValuePair<Found, int>(q.First(), q.Count())).ToList(); }

        // ---------- the days in numbers
        public static List<KeyValuePair<DateTime, double>> Line(object m, string key) { int k = Array.IndexOf(Nums, key); var r = new List<KeyValuePair<DateTime, double>>(); foreach (var d in Report1.L(m, "nums")) { DateTime t; var v = Report1.L(d, "v"); if (k >= 0 && k < v.Count && v[k] is double && DateTime.TryParseExact(Report1.S(d, "d"), "yyyy-MM-dd", C, DateTimeStyles.None, out t)) r.Add(new KeyValuePair<DateTime, double>(t, (double)v[k])); } return r; }
        // in how many days the disk is full, when it has been filling for a week or more: the middle of all the slopes, so one big download or one clean-up says nothing. NaN: it isn't, or it isn't known
        public static double FullIn(object m)
        {
            var l = Line(m, "free"); if (l.Count < 5 || (l[l.Count - 1].Key - l[0].Key).TotalDays < 6) return double.NaN; var s = new List<double>(); for (int i = 0; i < l.Count; i++) for (int j = i + 1; j < l.Count; j++) s.Add((l[j].Value - l[i].Value) / (l[j].Key - l[i].Key).TotalDays); double by = Mid(s); if (!(by < -0.05)) return double.NaN; double d = l[l.Count - 1].Value / -by; return d <= 90 ? Math.Max(1, d) : double.NaN;
        }
        static bool Late(object m) { return Report1.Get(m, "late") as bool? == true; }
        public static bool Silent(object m) { return Late(m) && Report1.Get(m, "always") as bool? == true; }
        // what stands out when the machines are held against each other
        public static List<Found> Odd(List<object> machines)
        {
            var r = new List<Found>(); Action<int, string, string, object[]> add = (lv, kind, form, args) => r.Add(new Found { Lv = lv, Kind = kind, Who = (string)args[0], Form = form, Args = args }); Func<object, string, double> F = (m, k) => Report1.N(Report1.Get(m, "facts"), k); Func<double, string> z = v => v.ToString("0", C); var here = machines.Where(m => !Late(m)).ToList();
            foreach (var m in machines.Where(Silent)) add(2, "silent", "{0} should always be on, but nothing comes from it.", new object[] { Report1.S(m, "name") });
            foreach (var m in here) { double d = FullIn(m); if (!double.IsNaN(d)) add(d <= 14 ? 2 : 1, "disk", "The disk of {0} is full in about {1} days, if it goes on like this.", new object[] { Report1.S(m, "name"), z(d) }); }
            foreach (var m in here) { double w = F(m, "wifi"); if (w >= 0 && w < 40) add(1, "wifi", "{0} has weak Wi-Fi: {1}%.", new object[] { Report1.S(m, "name"), z(w) }); }
            var net = here.Where(m => !double.IsNaN(F(m, "net"))).ToList(); if (net.Count >= 2) foreach (var m in net) { double v = F(m, "net"), o = Mid(net.Where(q => !ReferenceEquals(q, m)).Select(q => F(q, "net"))); if (v >= o * 2 && v >= o + 20) add(1, "slow", "The internet answers {0} slower than the others: {1} ms, not {2} ms.", new object[] { Report1.S(m, "name"), z(v), z(o) }); }
            var up = here.Where(m => !double.IsNaN(F(m, "updates"))).ToList(); var wait = up.Where(m => F(m, "updates") > 0).ToList(); if (wait.Count == 1 && up.Count > 1) add(1, "updates", "{0} is the only one with updates waiting.", new object[] { Report1.S(wait[0], "name") }); foreach (var m in here.Where(m => F(m, "restart") == 1)) add(1, "restart", "{0} needs a restart to finish its updates.", new object[] { Report1.S(m, "name") });
            return r.OrderByDescending(f => f.Lv).ToList();
        }
    }
}
