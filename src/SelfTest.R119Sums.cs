// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    static partial class SelfTest
    {
        // 22 Dec: an independent check of the sums, the lessons and the examples (24 findings) - one check per kind of fix
        static partial void R119SumsTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Func<List<string[]>, string, string> row = (r, name) => { var x = r.FirstOrDefault(y => y[1] == name); return x == null ? "(no " + name + " row)" : x[2]; };
            Action<string, List<string>> done = (what, bad) => { if (bad.Count > 0) throw new Exception(string.Join(" ; ", bad.Take(12).ToArray())); sb.AppendLine("       " + what); };
            Action<List<string>, string, string, string> has = (bad, what, got, want) => { if (got == null || got.IndexOf(want, StringComparison.Ordinal) < 0) bad.Add(what + ": \"" + got + "\", wanted \"" + want + "\""); };
            /* the examples and the wanted texts are written with a dot and a comma, so the numbers are printed that way here */
            Action<Action> us = f => { var was = Thread.CurrentThread.CurrentCulture; try { Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US"); f(); } finally { Thread.CurrentThread.CurrentCulture = was; } };

            T("checks state what they find out and of what", () =>
            {
                /* Ask finds a check by these two fields (AskChecks): one that states nothing is never offered, and a sentence in them would be an example question */
                var bad = new List<string>(); var ids = new HashSet<string>(FullView.AskChecksStated());
                foreach (var id in ids) { var s = FullView.AskStates(id); if (s[0].Length == 0 || s[1].Length == 0) bad.Add(id + " leaves a field empty"); foreach (var x in s[0].Concat(s[1])) if (x.Split(' ').Length > 3 || x.IndexOf('?') >= 0) bad.Add(id + ": \"" + x + "\" is no name of a thing or a finding"); if (Explain.Term("tb." + id) == null) bad.Add(id + " is no check"); }
                var l = Mcp.CheckList != null ? Mcp.CheckList() : null; if (l != null) foreach (var c in l.OfType<Dictionary<string, object>>()) if (c.ContainsKey("id") && !ids.Contains(c["id"] as string)) bad.Add((c["id"] as string) + " states nothing (src/Ask/AskChecks.cs)");
                done(ids.Count + " checks state both", bad);
            });
            T("r119 sums: futures take the price as quote pages show it", () => us(() =>
            {
                var bad = new List<string>(); Func<string, string, List<string[]>> fut = (c, p) => Calc.Door("futures", new[] { c, p, "1", "" }, a => Calc.FuturesCalc(a[0], a[1], a[2], a[3]));
                foreach (var g in new[] { "Corn", "Wheat", "Soybeans" })
                {
                    foreach (var p in new[] { "450", "450 cents", "450¢", "4.50", "$4.50" }) has(bad, g + " " + p, row(fut(g, p), "One contract controls"), "= $22,500");
                    has(bad, g + " 450'2", row(fut(g, "450'2"), "Price read as"), "450.25 cents = $4.5025 a bushel"); has(bad, g + " tick", row(fut(g, "450"), "Smallest move (one tick)"), "1/4 cent a bushel = $12.50");
                    foreach (var p in new[] { "$450", "40", "450'9", "$450 cents" }) { var r = fut(g, p); if (r.Count != 1 || r[0][0] != "2") bad.Add(g + " " + p + " should be asked again, was " + r[0][2]); }
                }
                has(bad, "corn 450", row(fut("Corn", "450"), "Price read as"), "450 cents = $4.50 a bushel"); has(bad, "crude", row(fut("WTI crude oil", "75"), "Price read as"), "$75.00 a barrel"); has(bad, "copper", row(fut("Copper", "425 cents"), "One contract controls"), "= $106,250");
                foreach (var f in Calc.Futures) if (f.Length != 6 || f[4] != "$" && f[4] != "cents" || row(fut(f[0], f[5]), "Price read as").StartsWith("(no", StringComparison.Ordinal)) bad.Add(f[0] + " has no quoting unit or its own price isn't read");
                done("corn 450, 450'2 and 4.50 are all about $4.50 a bushel; $450 is asked again", bad);
            }));
            T("r119 sums: 8% a year on 10,000 is 10,800 after one year", () => us(() =>
            {
                var bad = new List<string>(); Action<double, double, double, int, double> eq = (s, m, r, y, want) => { double got = Calc.Compound(s, m, r, y).Last(); if (Math.Abs(got - want) > 0.01) bad.Add(s + "+" + m + " at " + r + "% for " + y + ": " + got.ToString("0.00", CultureInfo.InvariantCulture) + ", wanted " + want); };
                eq(10000, 0, 8, 1, 10800); eq(1000, 0, 7, 10, 1967.15); eq(10000, 0, 12, 30, 299599.22); eq(5000, 300, 6, 20, 152067.27); eq(0, 100, 7, 40, 247154.20); eq(1000, 0, -5, 3, 857.375); eq(0, 100, 0, 10, 12000);
                has(bad, "6% compounded monthly", row(Calc.CompoundCalc("1000", "", "6%", "1"), "Quoted as compounded monthly?"), "6.17% a year"); done("the yearly rate is what the money grows in a year", bad);
            }));
            T("r119 sums: storage past 80% says so", () => us(() =>
            {
                var bad = new List<string>(); foreach (var n in new[] { "32 TB", "35 TB" }) has(bad, n, row(Calc.Growth(n, "1 TB a month", "40 TB"), "Full in"), "already 80% full or more");
                has(bad, "10 TB", row(Calc.Growth("10 TB", "1 TB a month", "40 TB"), "Full in"), "80% in 22 months"); done("a disk past 80% isn't told to order at 80%", bad);
            }));
            T("r119 sums: Wi-Fi signal, IPsec bytes and LTE peak by the standards", () => us(() =>
            {
                var bad = new List<string>(); Action<string, string, string> dbm = (g, w, want) => has(bad, "Wi-Fi " + g + " " + w, row(Calc.WifiRate(g, w, "2"), "Top MCS"), "about " + want + " dBm");
                dbm("4", "20", "-64"); dbm("4", "40", "-61"); dbm("5", "80", "-51"); dbm("6", "80", "-46"); dbm("6", "160", "-43"); dbm("7", "320", "-34");
                has(bad, "40 MHz", row(Calc.WifiRate("4", "40", "2"), "Wider isn't free"), "most of the band");
                has(bad, "IPsec", row(Calc.Stack("tcp ipv4 ipsec ethernet", "1500", ""), "Set the inner MTU to"), "1,443"); has(bad, "IPsec NAT", row(Calc.Stack("tcp ipv4 ipsec-natt ethernet", "1500", ""), "Set the inner MTU to"), "1,435");
                has(bad, "LTE 4x4", row(Calc.Cellular("LTE", "20 MHz", "4x4 256QAM", ""), "Peak (downlink)"), "392 Mbps"); has(bad, "LTE 2x2", row(Calc.Cellular("LTE", "20 MHz", "2x2 64QAM", ""), "Peak (downlink)"), "151 Mbps"); done("each generation has its own signal; IPsec 57 bytes; LTE 392 Mbps at most", bad);
            }));
            T("r119 sums: every calculator's example is what the tool gives", () => us(() =>
            {
                var run = Calc.Sums;
                var bad = new List<string>(); int n = 0;
                foreach (var kv in run)
                {
                    var ex = Examples.Get(kv.Key); if (ex == null) { bad.Add(kv.Key + " has no example"); continue; }
                    var a = ex.In.Concat(new[] { "", "", "", "" }).Take(4).ToArray(); var got = Calc.Door(kv.Key, a, kv.Value);
                    foreach (var w in ex.Rows)
                    {
                        if (kv.Key == "perunit" && w[1] == "In CA$") continue;   /* needs the day's rate */
                        var g = got.FirstOrDefault(x => x[1].Trim() == w[1] && x[2].Trim() == w[2]); n++;
                        if (g == null) { var near = got.FirstOrDefault(x => x[1].Trim() == w[1]); bad.Add(kv.Key + " shows \"" + w[1] + ": " + w[2] + "\", the tool gives \"" + (near == null ? "no such row" : near[2]) + "\""); }
                        else if (g[0] != w[0] || w[3] != "" && !g[3].StartsWith(w[3], StringComparison.Ordinal)) bad.Add(kv.Key + ", " + w[1] + ": level " + w[0] + " and \"" + w[3] + "\", the tool gives " + g[0] + " and \"" + g[3] + "\"");
                    }
                }
                done(n + " example rows of " + run.Count + " calculators are the tool's own", bad);
            }));
            T("r119 sums: a sentence in Ask fills a calculator, and what it can't place is never guessed", () => us(() =>
            {
                var bad = new List<string>(); Func<string, string, string> ask = (id, q) => { string[] b; var rows = FullView.AskSum(id, q, new List<string>(), new List<string>(), out b); return rows == null ? "" : string.Join(" / ", rows); };
                foreach (var w in new[] { "raid|How much space do I get from four 8 TB disks in RAID 5?|24 TB", "units|How many megabytes a second is 500 Mbps?|62.5 MB/s", "growth|I have 4 TB of 10 TB used and it grows 20% a year, when is it full?|5.1 years", "plan|Is 100 Mbps enough for two 4K streams and three video calls?|62 Mbps",
                    "ups|How long will a 600 Wh battery run a 200 W load?|about 2 h", "possize|With a 10000 account, 1% risk, entry 50 and stop 48, how many shares?|Shares: 50", "compound|What does 10000 become in 10 years at 8%?|$21,589", "sla|How much downtime a year is 99.9%?|8.8 h", "comunits|How many bushels of wheat are in a metric tonne?|36.74" })
                { var p = w.Split('|'); string got = ask(p[0], p[1]); if (got.IndexOf(p[2], StringComparison.Ordinal) < 0) bad.Add(p[0] + ": \"" + Draw.Trunc(got, 120) + "\" has no " + p[2]); }
                foreach (var w in new[] { "futures|What is one ES contract worth at 6000?", "stack|What's the MTU left inside WireGuard on a 1500 link?", "raid|What is RAID?", "growth|Is my drive full?" }) { var p = w.Split('|'); string got = ask(p[0], p[1]); if (got != "") bad.Add(p[0] + " guessed: " + Draw.Trunc(got, 120)); }
                done("nine sums asked in a sentence are worked out, four it can't know are not", bad);
            }));
            T("r119 sums: the order game only has lessons with an order", () =>
            {
                var bad = new List<string>(); string raw = Knowledge.RawText("learn"); int yes = 0;
                foreach (var b in raw.Replace("\r", "").Split(new[] { "\n== " }, StringSplitOptions.None).Skip(1))
                {
                    string id = b.Split('\n')[0].Split('|')[0].Trim(); bool on = b.Contains("\norder: yes"); if (on) yes++;
                    if (on && !b.Contains("\nladder: ")) bad.Add(id + " is marked but has no steps");
                    if (on && new[] { "use-around", "background-chatter", "inv-volatility", "inv-move", "inv-data", "streaming-vs-calls", "svchost", "services", "explorer", "system" }.Contains(id)) bad.Add(id + " has no order");
                }
                if (yes < 40) bad.Add("only " + yes + " lessons are marked"); done(yes + " lessons are marked as having an order", bad);
            });
            T("r119 sums: corrected facts stay corrected", () =>
            {
                var bad = new List<string>(); string all = Knowledge.RawText("learn") + Knowledge.RawText("terms") + Knowledge.RawText("processes") + Knowledge.RawText("examples");
                foreach (var old in new[] { "all one process", "the moment it arrives", "Draws console windows", "makes every site wait", "in case one needs restarting", "20, 40, 80 or 160 MHz.", "Monthly compounding", "Full size for a tunnel-free line", "is often a rogue device" }) if (all.Contains(old)) bad.Add("\"" + old + "\" is back");
                done("nine wrong or outdated sentences are gone", bad);
            });
        }
    }
}
