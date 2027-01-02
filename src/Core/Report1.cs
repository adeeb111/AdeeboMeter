// AdeeboMeter - one machine's report for My Machines: how it is made, read and cleaned. The machines, the collector and both windows share it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // one report, and what is made of text from another machine: known fields, short, no control characters, never more than this
    static class Report1
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; public const int Days = 7;
        public static Dictionary<string, object> Map(params object[] a) { var d = new Dictionary<string, object>(); for (int i = 0; i < a.Length; i += 2) d[(string)a[i]] = a[i + 1]; return d; }
        public static object Num(double v, int digits = 1) { return double.IsNaN(v) || double.IsInfinity(v) ? null : (object)Math.Round(v, digits); }
        public static string At(DateTime utc) { return utc.ToString("yyyy-MM-ddTHH:mm:ssZ", C); }
        public static DateTime Time(string s) { DateTime t; return DateTime.TryParseExact(s ?? "", "yyyy-MM-ddTHH:mm:ssZ", C, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t : DateTime.MinValue; }
        public static object Get(object d, string k) { var m = d as Dictionary<string, object>; object v; return m != null && m.TryGetValue(k, out v) ? v : null; }
        public static string S(object d, string k) { return Get(d, k) as string ?? ""; }
        public static double N(object d, string k) { var v = Get(d, k); return v is double ? (double)v : double.NaN; }
        public static List<object> L(object d, string k) { return Get(d, k) as List<object> ?? new List<object>(); }
        public static string Word(string s, int max = 160) { s = new string((s ?? "").Where(c => !char.IsControl(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format).ToArray()).Trim(); return s.Length <= max ? s : s.Substring(0, char.IsHighSurrogate(s[max - 1]) ? max - 1 : max); }
        static double Lv(object d, string k) { double v = N(d, k); return v == 0 || v == 1 || v == 2 ? v : 3; }
        // a bar: its name, how full (null: no bar), the words beside it, its level
        public static Dictionary<string, object> Bar(string name, double pct, string says, int lv) { return Map("n", name, "p", Num(pct, 0), "s", says, "l", (double)lv); }
        public static Dictionary<string, object> Group(string name, List<object> rows) { return Map("n", name, "r", rows); }
        public static List<object> Row(string name, string says, int lv = 3) { return new List<object> { name, says, (double)lv }; }
        // the days before today and today, oldest first; seen: was anything watched that day
        public static List<object> Week(DateTime today, Func<DateTime, int> level) { return Enumerable.Range(0, Days).Select(i => today.Date.AddDays(i - Days + 1)).Select(d => (object)Map("d", d.ToString("yyyy-MM-dd", C), "l", (double)level(d))).ToList(); }
        public static Dictionary<string, object> Clean(Dictionary<string, object> r)
        {
            DateTime day; return Map("name", Word(S(r, "name"), 40), "system", Word(S(r, "system"), 80), "kind", Word(S(r, "kind"), 12), "app", Word(S(r, "app"), 40), "at", At(Time(S(r, "at")) == DateTime.MinValue ? DateTime.UtcNow : Time(S(r, "at"))), "lv", Lv(r, "lv"), "head", Word(S(r, "head")), "line", Word(S(r, "line"), 240),
                "bars", L(r, "bars").Take(8).Select(b => (object)Map("n", Word(S(b, "n"), 30), "p", double.IsNaN(N(b, "p")) ? null : (object)Math.Max(0, Math.Min(100, N(b, "p"))), "s", Word(S(b, "s"), 30), "l", Lv(b, "l"))).ToList(),
                "days", L(r, "days").Take(Days).Where(d => DateTime.TryParseExact(S(d, "d"), "yyyy-MM-dd", C, DateTimeStyles.None, out day)).Select(d => (object)Map("d", S(d, "d"), "l", Lv(d, "l"))).ToList(),
                "log", L(r, "log").Take(12).Select(l => (object)Map("t", At(Time(S(l, "t"))), "s", Word(S(l, "s"), 240), "l", Lv(l, "l"))).ToList(),
                "night", Overnight.Clean(Get(r, "night")), "strip", Together.CleanStrip(Get(r, "strip")), "nums", Together.CleanDays(L(r, "nums")), "facts", Together.CleanFacts(Get(r, "facts")),
                "more", L(r, "more").Take(20).Select(g => (object)Group(Word(S(g, "n"), 60), L(g, "r").Take(40).Select(x => x as List<object>).Where(x => x != null && x.Count >= 2 && x[0] is string && x[1] is string).Select(x => (object)new List<object> { Word((string)x[0], 80), Word((string)x[1], 160), x.Count > 2 && x[2] is double && ((double)x[2] == 0 || (double)x[2] == 1 || (double)x[2] == 2) ? x[2] : 3.0 }).ToList())).ToList());
        }
    }
}
