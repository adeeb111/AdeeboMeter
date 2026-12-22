// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    static partial class SelfTest
    {
        // 21 Dec: the calculators answered some inputs from only part of what was typed. Now all of it is used, or the row says what wasn't read
        static partial void R119Break2Tests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Func<List<string[]>, string, string> row = (r, name) => { var x = r.FirstOrDefault(y => y[1] == name); return x == null ? "(no " + name + " row)" : x[2]; };
            Func<double, string, string> num = (v, f) => v.ToString(f, CultureInfo.CurrentCulture);
            Action<string, List<string>> done = (what, bad) => { if (bad.Count > 0) throw new Exception(string.Join(" ; ", bad.ToArray())); sb.AppendLine("       " + what); };
            Action<List<string>, string, string, string> has = (bad, what, got, want) => { if (got == null || got.IndexOf(want, StringComparison.Ordinal) < 0) bad.Add(what + ": \"" + got + "\", wanted " + want); };
            Action<List<string>, string, List<string[]>> no = (bad, what, r) => { if (r.Count != 1 || r[0][0] != "2") bad.Add(what + " should be refused, was: " + r[0][1] + " " + r[0][2]); };

            T("r119 break2: UPS counts batteries, not amp-hours, and uses every number", () =>
            {
                var bad = new List<string>();
                foreach (var b in new[] { "12 V x 9 Ah", "12V*9Ah", "12 V 9 Ah" }) has(bad, b, row(Calc.Ups(b, "100 W", ""), "On paper"), "from 108 Wh");
                foreach (var b in new[] { "2 x 12 V x 9 Ah", "12 V x 9 Ah x 2", "12 V 9 Ah x2", "216 Wh, 1500 VA" }) has(bad, b, row(Calc.Ups(b, "100 W", ""), "On paper"), "from 216 Wh");
                no(bad, "1 200 Wh", Calc.Ups("1 200 Wh", "100 W", "")); no(bad, "two different batteries", Calc.Ups("12 V 9 Ah + 12 V 7 Ah", "100 W", ""));
                done("12 V x 9 Ah is 108 Wh; 1 200 Wh is asked again", bad);
            });
            T("r119 break2: storage growth reads yearly, weekly and daily", () =>
            {
                var bad = new List<string>(); Func<string, string> y = g => row(Calc.Growth("10 TB", g, ""), "In 12 months");
                foreach (var p in new[] { "yearly|a year", "annually|a year", "monthly|a month", "weekly|a week", "daily|a day", "quarterly|per quarter", "hourly|an hour" }) { var q = p.Split('|'); if (q[0] == "hourly") q[1] = "per hour"; if (y("1% " + q[0]) != y("1% " + q[1])) bad.Add("1% " + q[0] + " = " + y("1% " + q[0])); }
                has(bad, "10% yearly", y("10% yearly"), "11 TB"); has(bad, "2 TB yearly", y("2 TB yearly"), "12 TB");
                no(bad, "3% every 2 weeks", Calc.Growth("10 TB", "3% every 2 weeks", "40 TB")); no(bad, "3% p.a.", Calc.Growth("10 TB", "3% p.a.", "40 TB"));
                done("10% yearly is 11 TB after a year", bad);
            });
            T("r119 break2: money and game boxes refuse a unit or period they don't use", () =>
            {
                var bad = new List<string>();
                no(bad, "0.5% per month", Calc.CompoundCalc("1000", "200", "0.5% per month", "10")); no(bad, "24 months", Calc.CompoundCalc("1000", "200", "6%", "24 months")); no(bad, "50 a week", Calc.CompoundCalc("1000", "50 a week", "6%", "10"));
                if (row(Calc.CompoundCalc("1000", "200 a month", "6% a year", "10 years"), "After 10 years") != row(Calc.CompoundCalc("1000", "200", "6", "10"), "After 10 years")) bad.Add("the box's own unit changed the answer");
                no(bad, "40% a year", Calc.TradeLat("40", "150", "40% a year")); no(bad, "1000 EUR from CAD", Calc.FxConv("1000 EUR", "CAD", "USD", "")); no(bad, "$50 risk", Calc.PosSize("20000", "$50", "50", "47"));
                has(bad, "31 ms of interpolation", row(Calc.TickRate("20", "40", "31 ms"), "You see the game"), "51 ms late");
                done("0.5% per month, 24 months, 50 a week, 40% a year and 1000 EUR from CAD are asked again; 31 ms is a time", bad);
            });
            T("r119 break2: jitter buffer reads the unit on the delay", () =>
            {
                var bad = new List<string>(); Func<string, string> b = d => Calc.JitterBuf(d, "20", "")[0][2];
                if (b("0.5 s") != b("500 ms") || b("0.02-0.07 s") != b("20-70 ms") || b("30000 us") != b("30 ms") || b("20 to 70 ms") != b("20-70 ms")) bad.Add(b("0.5 s") + " / " + b("0.02-0.07 s") + " / " + b("30000 us") + " / " + b("20 to 70 ms"));
                no(bad, "2 min", Calc.JitterBuf("2 min", "20", "")); done("0.5 s is 500 ms", bad);
            });
            T("r119 break2: link budget refuses a distance that could be two", () =>
            {
                var bad = new List<string>(); Func<string, List<string[]>> l = d => Calc.LinkBudget("20 dBm", "23", d, "");
                has(bad, "35786 km", row(l("35786 km at 12 GHz"), "Free-space loss"), num(205.1, "0.#") + " dB");
                foreach (var d in new[] { "35,786 km at 12 GHz", "12 500 m at 5.8 GHz", "1e3 m at 5.8 GHz" }) no(bad, d, l(d));
                if (l("1,5 km at 5,800 GHz")[0][2] != l("1500 m at 5800 MHz")[0][2]) bad.Add("decimal commas lost"); done("35,786 km, 12 500 m and 1e3 m are asked again", bad);
            });
            T("r119 break2: any script's digits and a pasted page", () =>
            {
                var bad = new List<string>(); Func<string, string> d = s => Calc.Door(new[] { s }, a => Calc.Wildcard(a[0]))[0][2];
                if (d("/\u0662\u0664") != "255.255.255.0" || d("/\u09E8\u09EA") != "255.255.255.0") bad.Add("/24 in Arabic or Bengali digits: " + d("/\u0662\u0664") + ", " + d("/\u09E8\u09EA"));
                if (Calc.Digits09("\u0661\u066B\u0665") != "1.5") bad.Add("the Arabic decimal mark: " + Calc.Digits09("\u0661\u066B\u0665"));
                var sw = System.Diagnostics.Stopwatch.StartNew(); var r = Calc.Door(new[] { "LTE", "20 MHz", new string('1', 1000000) }, a => Calc.Cellular(a[0], a[1], a[2], "")); if (r[0][1] != "Box 3" || r[0][2].Length > 100 || sw.ElapsedMilliseconds > 1000) bad.Add("a million characters: " + r[0][1] + ", " + sw.ElapsedMilliseconds + " ms");
                done("digits of any script are read, a million characters are refused at once", bad);
            });
            T("r119 break2: data use - a giant number and two qualities", () =>
            {
                var bad = new List<string>(); no(bad, "400 digits of hours", Calc.DataUse(new string('9', 400) + " h", "", "")); no(bad, "4K and HD", Calc.DataUse("2 h 4K and 1 h HD", "", ""));
                if (Calc.DataUse("3 h ultra hd", "", "")[0][2] != Calc.DataUse("3 h 4K", "", "")[0][2] || Calc.DataUse("3 h full hd 1080p", "", "")[0][0] != "0") bad.Add("one quality written twice was refused"); done("no crash on 400 digits; a mix is asked again", bad);
            });
            T("r119 break2: plan never counts 1000 of something as one", () =>
            {
                var bad = new List<string>(); no(bad, "10000 4k", Calc.Plan("300", "20", "10000 4k"));
                foreach (var w in new[] { "2 4k and 1000 call", "2 4k 1000 call" }) { var r = Calc.Plan("300", "20", w); if (r[0][0] == "0") bad.Add(w + " is green"); has(bad, w, row(r, "Counted"), "not counted: 1000 call"); }
                done("1000 call is named as not counted", bad);
            });
            T("r119 break2: a futures name has to be that contract", () =>
            {
                var bad = new List<string>(); foreach (var c in new[] { "micro gold", "micro WTI", "mini corn", "soybean oil", "soybean meal", "heating oil" }) no(bad, c, Calc.FuturesCalc(c, "50", "1", ""));
                foreach (var c in new[] { "gold futures (GC)", "WTI (CL)", "crude oil", "Henry Hub natural gas" }) if (Calc.FuturesCalc(c, "50", "1", "")[0][0] != "0") bad.Add(c + " refused");
                no(bad, "0.60 a litre", Calc.FuturesCalc("crude", "0.60 a litre", "1", "")); done("micro gold isn't 100 oz, soybean oil isn't soybeans", bad);
            });
            T("r119 break2: cellular takes one carrier in MHz", () =>
            {
                var bad = new List<string>(); foreach (var b in new[] { "3x20 MHz", "5x20 MHz" }) no(bad, b, Calc.Cellular("LTE", b, "4x4", "")); foreach (var b in new[] { "100 kHz", "100+100 MHz" }) no(bad, b, Calc.Cellular("NR", b, "4x4", "30"));
                foreach (var b in new[] { "20 MHz", "20", "20mhz", "20 MHz channel" }) if (Calc.Cellular("LTE", b, "4x4", "")[0][0] != "0") bad.Add(b + " refused"); done("3x20 MHz isn't a 3 MHz carrier", bad);
            });
            T("r119 break2: a price keeps its cents and its small digits", () =>
            {
                var bad = new List<string>(); has(bad, "0.004", row(Calc.Pnl("0.004", "", "100000", ""), "Break-even sell price"), "$" + num(0.004, "0.000")); has(bad, "1000.40", row(Calc.Pnl("1000.40", "", "10", ""), "Break-even sell price"), "$" + num(1000.40, "N2"));
                has(bad, "average", row(Calc.AvgCost("0.004, 0.006", ""), "Average cost"), "$" + num(0.005, "0.000")); done("$0.004 isn't $0.00", bad);
            });
            T("r119 break2: a troy ounce by name", () =>
            {
                var bad = new List<string>(); foreach (var u in new[] { "troy ounce", "troy ounces", "ounce" }) if (row(Calc.ComConv("1", u, ""), "gram") != row(Calc.ComConv("1", "troy oz", ""), "gram")) bad.Add(u + ": " + Calc.ComConv("1", u, "")[0][2]); done("troy ounce, troy ounces", bad);
            });
            T("r119 break2: backup - the daily change is one share or one size", () =>
            {
                var bad = new List<string>(); foreach (var c in new[] { "-3%", "60 GB, 5%", "3% of 60 GB", "5% a week" }) no(bad, c, Calc.Backup("2 TB", "1 Gbps", c));
                if (row(Calc.Backup("2 TB", "1 Gbps", "5% a day"), "Each night") != row(Calc.Backup("2 TB", "1 Gbps", "100 GB daily"), "Each night")) bad.Add("5% a day isn't 100 GB daily"); done("60 GB, 5% isn't 60%", bad);
            });
        }
    }
}
