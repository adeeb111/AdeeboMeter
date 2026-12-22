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
                var run = new Dictionary<string, Func<string[], List<string[]>>> {
                    { "stack", a => Calc.Stack(a[0], a[1], a[2]) }, { "vlsm", a => Calc.Vlsm(a[0], a[1]) }, { "bandwidth", a => Calc.Bandwidth(a[0], a[1], a[2]) }, { "binhex", a => Calc.Number(a[0]) }, { "wildcard", a => Calc.Wildcard(a[0]) }, { "v6split", a => Calc.V6Split(a[0], a[1]) },
                    { "bdp", a => Calc.Bdp(a[0], a[1], a[2]) }, { "units", a => Calc.Units(a[0]) }, { "cellular", a => Calc.Cellular(a[0], a[1], a[2], a[3]) }, { "wifirate", a => Calc.WifiRate(a[0], a[1], a[2]) }, { "linkbudget", a => Calc.LinkBudget(a[0], a[1], a[2], a[3]) }, { "raid", a => Calc.Raid(a[0], a[1], a[2]) },
                    { "backup", a => Calc.Backup(a[0], a[1], a[2]) }, { "ups", a => Calc.Ups(a[0], a[1], a[2]) }, { "sla", a => Calc.Sla(a[0]) }, { "growth", a => Calc.Growth(a[0], a[1], a[2]) }, { "stream", a => Calc.Stream(a[0], a[1], a[2]) }, { "datause", a => Calc.DataUse(a[0], a[1], a[2]) }, { "plan", a => Calc.Plan(a[0], a[1], a[2]) },
                    { "tdm", a => Calc.Tdm(a[0], a[1]) }, { "jitterbuf", a => Calc.JitterBuf(a[0], a[1], a[2]) }, { "pnl", a => Calc.Pnl(a[0], a[1], a[2], a[3]) }, { "possize", a => Calc.PosSize(a[0], a[1], a[2], a[3]) }, { "avgcost", a => Calc.AvgCost(a[0], a[1]) }, { "compound", a => Calc.CompoundCalc(a[0], a[1], a[2], a[3]) },
                    { "pctback", a => Calc.PctBack(a[0]) }, { "tradelat", a => Calc.TradeLat(a[0], a[1], a[2]) }, { "comunits", a => Calc.ComConv(a[0], a[1], a[2]) }, { "futures", a => Calc.FuturesCalc(a[0], a[1], a[2], a[3]) }, { "perunit", a => Calc.PerUnit(a[0], a[1], a[2], a[3]) }, { "tickrate", a => Calc.TickRate(a[0], a[1], a[2]) } };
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
