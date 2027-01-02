// AdeeboMeter without a window - what the sensors felt, over time: a line every five minutes, kept a year. Each sensor under its own name, so one can come and go.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    static class Senses
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static readonly Book book = new Book("sensors", () => Path.Combine(Cfg.DataDir, "history"), 2016, false); static readonly object k = new object();
        sealed class Live { public Felt F; public double At, Sum, Odd, Air; public int N; }   /* Odd, Air: for how many looks in a row */ static readonly Dictionary<string, Live> live = new Dictionary<string, Live>(StringComparer.Ordinal); static long slot = -1; static double lookedAt = double.NaN; static long begun; static readonly Dictionary<string, double> told = new Dictionary<string, double>(StringComparer.Ordinal);
        sealed class Known { public long Seen; public string What = ""; } static readonly Dictionary<string, Known> known = new Dictionary<string, Known>(StringComparer.Ordinal); static bool loaded; static double saved = double.NaN; const string List = "sensors.txt"; internal const double Silent = 1800;
        static Dictionary<string, Habits.Normal[]> usual; static double usualAt;
        internal static void ResetForTest() { lock (k) { book.Forget(); live.Clear(); known.Clear(); told.Clear(); slot = -1; lookedAt = saved = double.NaN; loaded = false; usual = null; } }
        static long Unix { get { return (long)Clocks.Seconds(Clocks.Utc()); } }
        // what its owner calls it (sensor_names), or its own name
        static string Named(string id) { string s; return Cfg.SensorNames.TryGetValue(id, out s) ? s : id; }
        static string Words(Felt f) { return Named(f.Id) + " " + f.Kind.Words + (f.Part == "" ? "" : " " + f.Part); }

        // one look, once a minute
        public static void Take(List<Felt> l)
        {
            double up = Clocks.Up(); string line = null; long s = (long)(up / 60 / Habits.Step); lock (k)
            {
                if (slot >= 0 && s != slot) { var had = live.Where(z => z.Value.N > 0).OrderBy(z => z.Key, StringComparer.Ordinal).ToList(); if (had.Count > 0) line = Habits.Head(slot, up) + string.Join(";", had.Select(z => z.Key + "=" + (z.Value.Sum / z.Value.N).ToString("0.###", C))); foreach (var z in had) { z.Value.Sum = 0; z.Value.N = 0; } }
                if (double.IsNaN(lookedAt)) begun = Unix; slot = s; lookedAt = up; foreach (var f in l) { Live v; if (!live.TryGetValue(f.Key, out v)) live[f.Key] = v = new Live(); v.F = f; v.At = up; v.Sum += f.Value; v.N++; } foreach (var x in live.Where(z => up - z.Value.At > 86400).Select(z => z.Key).ToList()) live.Remove(x);
            }
            if (line != null && Cfg.History) book.Add(line);
        }
        public static void Tidy() { book.Tidy(54, f => false); }

        // a new one is news, one that fell silent is a trouble - for three days, then it was taken away
        internal static void Judge(Action<string, string, string> trouble, Action<string> stay, Action<string> drop)
        {
            var say = new List<string>(); lock (k)
            {
                double up = Clocks.Up(); if (double.IsNaN(lookedAt)) return; if (up - lookedAt > 180) { foreach (var z in known.Keys) stay("sensor:" + z); return; }   /* just awake: look first */ if (!loaded) { loaded = true; foreach (var r in Store.Read(List)) { long n; if (r.Length == 3 && long.TryParse(r[1], NumberStyles.None, C, out n)) known[r[0]] = new Known { Seen = n, What = r[2] }; } foreach (var x in known.Values) x.Seen = Math.Min(x.Seen, Unix); }
                bool change = false; foreach (var g in live.Values.Where(v => v.F.Around && up - v.At < 180).GroupBy(v => v.F.Id)) { Known n; string what = string.Join(", ", g.Select(v => v.F.Kind.Words).Distinct()); if (!known.TryGetValue(g.Key, out n)) { known[g.Key] = n = new Known(); say.Add("A sensor was found: " + Named(g.Key) + " (" + what + ")."); change = true; } n.Seen = Unix; n.What = what; }
                foreach (var z in known.ToList()) { double gone = Unix - z.Value.Seen; if (gone > 3 * 86400) { known.Remove(z.Key); drop("sensor:" + z.Key); change = true; } else if (Unix - Math.Max(begun, z.Value.Seen) < Silent) { if (gone >= Silent) stay("sensor:" + z.Key); } else trouble("sensor:" + z.Key, "The sensor " + Named(z.Key) + " (" + z.Value.What + ") doesn't answer any more. Check its wires.", "The sensor " + Named(z.Key) + " answers again."); }
                if (change || double.IsNaN(saved) || up - saved > 3600) { saved = up; Store.Write(List, known.Select(z => new[] { z.Key, z.Value.Seen.ToString(C), z.Value.What })); }
                foreach (var v in live.Values.Where(v => v.F.Around && up - v.At < 180))
                {
                    var f = v.F; Func<string, double, bool> again = (w, every) => { double at; if (told.TryGetValue(w + f.Key, out at) && up - at < every) return false; told[w + f.Key] = up; return true; };
                    if (f.Kind.Key == "co2") { v.Air = f.Value >= 1400 ? v.Air + 1 : 0; if (v.Air >= 10 && again("air", 21600)) say.Add("The air is used up: " + f.Kind.Say(f.Value) + " CO2 (" + Named(f.Id) + "). Fresh air is about 420. Open a window."); }
                    double far = f.Kind.Key == "temperature" ? 5 : f.Kind.Key == "humidity" ? 20 : 0; if (far == 0) continue; var u = Usual(f.Key); v.Odd = Strange(f, u, far) ? v.Odd + 1 : 0; if (v.Odd >= 20 && again("odd", 43200)) say.Add("Not as usual, " + Words(f) + ": " + f.Kind.Say(f.Value) + ", usually " + f.Kind.Say(u.Mid) + " at this hour.");
                }
            }
            foreach (var s in say) Notes.Log("hardware", 3, s, "", "");
        }
        internal static bool Strange(Felt f, Habits.Normal u, double far) { return u != null && !double.IsNaN(u.Mid) && Math.Abs(f.Value - u.Mid) >= far && (f.Value > u.High + far / 3 || f.Value < u.Low - far / 3); }

        // ---------- the history
        static IEnumerable<KeyValuePair<DateTime, string>> Rows(DateTime a, DateTime b) { foreach (var l in Habits.Slice(book, a, b)) { var c = l.Split(new[] { ',' }, 5); DateTime t; if (c.Length == 5 && Habits.When(c, out t) && t >= a && t < b) yield return new KeyValuePair<DateTime, string>(t, c[4]); } }
        static IEnumerable<KeyValuePair<string, double>> Values(string s) { foreach (var p in s.Split(';')) { int i = p.LastIndexOf('='); double v; if (i > 0 && double.TryParse(p.Substring(i + 1), NumberStyles.Float, C, out v)) yield return new KeyValuePair<string, double>(p.Substring(0, i), v); } }
        internal static List<KeyValuePair<DateTime, double>> Points(string key, DateTime a, DateTime b) { var r = new List<KeyValuePair<DateTime, double>>(); string find = key + "="; foreach (var x in Rows(a, b)) { string s = x.Value; int i = s.StartsWith(find, StringComparison.Ordinal) ? 0 : s.IndexOf(";" + find, StringComparison.Ordinal) + 1; if (i == 0 && !s.StartsWith(find, StringComparison.Ordinal)) continue; i += find.Length; int e = s.IndexOf(';', i); double v; if (double.TryParse(e < 0 ? s.AsSpan(i) : s.AsSpan(i, e - i), NumberStyles.Float, C, out v)) r.Add(new KeyValuePair<DateTime, double>(x.Key, v)); } return r; }
        static Habits.Normal Usual(string key)
        {
            double up = Clocks.Up(); if (usual == null || up - usualAt > 3600) { var by = new Dictionary<string, List<KeyValuePair<DateTime, double>>>(StringComparer.Ordinal); foreach (var x in Rows(Clocks.Utc().AddDays(-Habits.Days), Clocks.Utc())) foreach (var v in Values(x.Value)) { List<KeyValuePair<DateTime, double>> l; if (!by.TryGetValue(v.Key, out l)) by[v.Key] = l = new List<KeyValuePair<DateTime, double>>(); l.Add(new KeyValuePair<DateTime, double>(x.Key, v.Value)); } usual = by.ToDictionary(z => z.Key, z => Habits.Hours(z.Value), StringComparer.Ordinal); usualAt = up; }
            Habits.Normal[] n; return usual.TryGetValue(key, out n) ? n[Clocks.Utc().ToLocalTime().Hour] : null;
        }

        // which one is meant: its full name, the sensor with what it measures, or only what it measures when just one does. several: the ones it could be
        internal static Felt Find(string what, out List<string> several)
        {
            several = new List<string>(); List<Felt> l; lock (k) l = live.Values.Select(v => v.F).ToList(); string w = what.Trim(); Func<string, bool> same = s => string.Equals(s, w, StringComparison.OrdinalIgnoreCase); var f = l.FirstOrDefault(z => same(z.Key)) ?? l.FirstOrDefault(z => same(Words(z)) || same(Named(z.Id) + " " + z.Kind.Key) || same(Named(z.Id) + "/" + z.Kind.Key)); if (f != null) return f;
            var some = l.Where(z => same(z.Kind.Key) || same(z.Kind.Words)).ToList(); if (some.Count > 1 && some.Any(z => z.Around)) some = some.Where(z => z.Around).ToList(); if (some.Count == 0) some = l.Where(z => same(z.Id) || same(Named(z.Id))).ToList(); if (some.Count == 1) return some[0]; several = some.Select(z => z.Key).ToList(); if (some.Count > 0) return null;
            // one that isn't there any more: by its owner's name or its own, with what it measured
            string id = ""; foreach (var z in Cfg.SensorNames.Select(z => new[] { z.Value, z.Key }).Concat(KnownIds().Select(z => new[] { z, z }))) if (w.StartsWith(z[0], StringComparison.OrdinalIgnoreCase) && (w.Length == z[0].Length || w[z[0].Length] == ' ' || w[z[0].Length] == '/')) { id = z[1]; w = w.Substring(z[0].Length).Trim(' ', '/'); break; }
            if (id != "" && w == "") { Known n; lock (k) known.TryGetValue(id, out n); var kinds = n == null ? new List<Sense>() : Sense.All.Where(z => n.What.Split(new[] { ", " }, StringSplitOptions.None).Contains(z.Words)).ToList(); if (kinds.Count == 1) return new Felt { Id = id, Kind = kinds[0], Around = true }; several = kinds.Select(z => id + "/" + z.Key).ToList(); return null; }
            if (id != "") { var word = Sense.All.FirstOrDefault(z => same(z.Words)); w = id + "/" + (word == null ? w : word.Key); }
            int i = w.IndexOf('/'); if (i < 1) return null; string kind = w.Substring(i + 1), part = ""; int j = kind.IndexOf('.'); if (j > 0) { part = kind.Substring(j + 1); kind = kind.Substring(0, j); } var s0 = Sense.Of(kind.ToLowerInvariant()); return s0 == null ? null : new Felt { Id = w.Substring(0, i), Kind = s0, Part = part };   /* one that isn't there any more still has its history */
        }
        static List<string> KnownIds() { lock (k) return known.Keys.ToList(); }
        internal static List<string> Keys { get { lock (k) return live.Keys.OrderBy(z => z, StringComparer.Ordinal).ToList(); } }
        public static string Title(Felt f) { return Words(f); }

        static object N(double v, int d) { return double.IsNaN(v) ? null : (object)Math.Round(v, d); }
        static Dictionary<string, object> Map(params object[] a) { var d = new Dictionary<string, object>(); for (int i = 0; i < a.Length; i += 2) d[(string)a[i]] = a[i + 1]; return d; }
        internal static Dictionary<string, object> Tell()
        {
            List<KeyValuePair<string, Live>> l; double up = Clocks.Up(); bool looked; lock (k) { looked = !double.IsNaN(lookedAt); l = live.OrderByDescending(z => z.Value.F.Around).ThenBy(z => z.Value.F.Id, StringComparer.Ordinal).ThenBy(z => Array.IndexOf(Sense.All, z.Value.F.Kind)).ThenBy(z => z.Key, StringComparer.Ordinal).ToList(); }
            if (!looked) return Map("summary", !Cfg.Deep ? "Looking deeper into the device is off in the settings (deep_checks)." : !Cfg.Sensors ? "The sensors are off in the settings (sensors=no)." : "Not looked yet: that takes a minute after the start.", "sensors", new List<object>());
            string hint = Sensors.Hint; if (l.Count == 0) return Map("summary", "No sensor was found on this device." + (hint == "" ? "" : " " + hint), "sensors", new List<object>());
            var now = Clocks.Utc(); var day = new Dictionary<string, List<KeyValuePair<DateTime, double>>>(StringComparer.Ordinal); foreach (var x in Rows(now.AddHours(-24), now)) foreach (var v in Values(x.Value)) { List<KeyValuePair<DateTime, double>> p; if (!day.TryGetValue(v.Key, out p)) day[v.Key] = p = new List<KeyValuePair<DateTime, double>>(); p.Add(new KeyValuePair<DateTime, double>(x.Key, v.Value)); }
            var rows = new List<object>(); var says = new List<string>(); var odd = new List<string>(); foreach (var z in l)
            {
                var f = z.Value.F; double age = up - z.Value.At; bool here = age < 180; List<KeyValuePair<DateTime, double>> p; if (!day.TryGetValue(z.Key, out p)) p = new List<KeyValuePair<DateTime, double>>(); Habits.Normal u; lock (k) u = Usual(z.Key); Func<double, double> ago = h => { var q = p.Where(t => Math.Abs((now.AddHours(-h) - t.Key).TotalMinutes) <= 10).ToList(); return q.Count == 0 ? double.NaN : q.Average(t => t.Value); };
                double hour = ago(1), three = ago(3), was = f.Kind.Key == "pressure" ? three : hour, by = f.Value - was, least = f.Kind.Key == "temperature" ? 0.5 : f.Kind.Key == "humidity" ? 4 : f.Kind.Key == "pressure" ? 1.5 : Math.Max(Math.Abs(was) * 0.15, 0.01); string goes = double.IsNaN(by) ? "" : by >= least ? "rising" : by <= -least ? "falling" : "steady"; double far = f.Kind.Key == "temperature" ? 5 : f.Kind.Key == "humidity" ? 20 : 0; bool strange = here && far > 0 && Strange(f, u, far);
                var top = p.OrderByDescending(t => t.Value).FirstOrDefault(); var low = p.OrderBy(t => t.Value).FirstOrDefault(); string at = "HH:mm"; if (here && f.Around) says.Add(Words(f) + " " + f.Kind.Say(f.Value) + (goes == "rising" || goes == "falling" ? " (" + goes + ")" : "")); if (strange) odd.Add(Words(f) + ": usually " + f.Kind.Say(u.Mid) + " at this hour");
                rows.Add(Map("name", z.Key, "sensor", Named(f.Id), "measures", f.Kind.Key, "what", Words(f), "where", f.Around ? "around the device" : "inside the device", "answers", here, "value", here ? N(f.Value, 3) : null, "unit", f.Kind.Unit.Trim(), "says", here ? f.Kind.Say(f.Value) : "no answer for " + Math.Round(age / 60).ToString(C) + " minutes", "an_hour_ago", N(hour, 2), "three_hours_ago", N(three, 2), "goes", goes,
                    "usual", u == null ? null : N(u.Mid, 2), "unusual", strange, "least_24h", p.Count == 0 ? null : N(low.Value, 2), "least_at", p.Count == 0 ? null : low.Key.ToLocalTime().ToString(at, C), "most_24h", p.Count == 0 ? null : N(top.Value, 2), "most_at", p.Count == 0 ? null : top.Key.ToLocalTime().ToString(at, C)));
            }
            string s = says.Count > 0 ? string.Join(", ", says.Take(6)) + (says.Count > 6 ? " and " + (says.Count - 6).ToString(C) + " more" : "") + "." : l.Any(z => z.Value.F.Around) ? "The sensors around this device don't answer right now." : "No sensor for the surroundings was found, only the device's own." + (hint == "" ? "" : " " + hint); if (says.Count > 0) s = char.ToUpperInvariant(s[0]) + s.Substring(1); if (odd.Count > 0) s += " Not as usual: " + string.Join("; ", odd) + ".";
            return Map("summary", s, "sensors", rows, "history_is_kept", "a year, a line every five minutes", "names", "sensor_names in the settings gives them names of your own");
        }
        // at one moment, against the hour before
        internal static List<object> At(DateTime utc, List<string> changed)
        {
            var r = new List<object>(); KeyValuePair<DateTime, string>? here = null; var before = new Dictionary<string, List<double>>(StringComparer.Ordinal); var all = Rows(utc.AddMinutes(-75), utc.AddMinutes(10)).ToList(); foreach (var x in all) if (Math.Abs((x.Key.AddMinutes(2.5) - utc).TotalMinutes) <= 7.6 && (here == null || Math.Abs((x.Key.AddMinutes(2.5) - utc).TotalMinutes) < Math.Abs((here.Value.Key.AddMinutes(2.5) - utc).TotalMinutes))) here = x; if (here == null) return r;
            foreach (var x in all.Where(z => z.Key < here.Value.Key.AddMinutes(-6))) foreach (var v in Values(x.Value)) { List<double> l; if (!before.TryGetValue(v.Key, out l)) before[v.Key] = l = new List<double>(); l.Add(v.Value); }
            foreach (var v in Values(here.Value.Value)) { List<string> more; var f = Find(v.Key, out more); if (f == null) continue; List<double> l; double m = before.TryGetValue(v.Key, out l) && l.Count >= 3 ? l.OrderBy(z => z).ElementAt(l.Count / 2) : double.NaN; r.Add(Map("name", v.Key, "what", Words(f), "says", f.Kind.Say(v.Value), "value", N(v.Value, 2), "hour_before", N(m, 2))); double far = f.Kind.Key == "temperature" ? 3 : f.Kind.Key == "humidity" ? 12 : f.Kind.Key == "co2" ? 400 : 0; if (far > 0 && Math.Abs(v.Value - m) >= far) changed.Add(Words(f) + " " + f.Kind.Say(v.Value) + " (before: " + f.Kind.Say(m) + ")"); }
            return r;
        }
    }
}
