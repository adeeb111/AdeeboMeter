using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Text;

namespace AdeeboMeter
{
    // 30 Dec: My Machines - this PC's side of it. The collector is tested with the engine (linux/SelfTest.Machines.cs)
    static partial class SelfTest
    {
        static partial void MachinesTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> end = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            T("my machines: this PC makes the same key and the same proof as the collector, and nobody else can read or change a line", () =>
            {
                var bad = new List<string>(); const string a = "00112233445566778899aabbccddeeff", b = "ffeeddccbbaa99887766554433221100"; var key = FarLine.CodeKey("k7qf 2m8p-9dxr"); if (!FarLine.Hex(key).StartsWith("6c145930f45df8cc", StringComparison.Ordinal)) bad.Add("another key than on Linux: " + FarLine.Hex(key));
                string s = FarLine.Seal(key, "in", a, b, "h\u00e9llo"); if (FarLine.Open(key, "in", a, b, s) != "h\u00e9llo") bad.Add("not read back"); if (FarLine.Open(key, "out", a, b, s) != null || FarLine.Open(key, "in", b, a, s) != null) bad.Add("played again"); var x = Convert.FromBase64String(s); x[20] ^= 1; if (FarLine.Open(key, "in", a, b, Convert.ToBase64String(x)) != null) bad.Add("changed on the way"); end(bad);
            });
            T("my machines: off by default and nowhere in the bar; on, it stands under My Security and is only sent to the home network", () =>
            {
                var bad = new List<string>(); bool was = Cfg.Machines; string nav = Cfg.Nav; try
                {
                    if (!Cfg.Known.Contains("machines")) bad.Add("the setting isn't known"); Cfg.Nav = "home,check,pc,myapps,sec,time,toolbox"; Cfg.Machines = false; if (FullView.NavBar().Contains("machines") || FullView.NavMore().Contains("machines") || !Cfg.NavOff("machines")) bad.Add("off, and still shown"); Cfg.Machines = true; if (string.Join(",", FullView.NavBar()) != "home,check,pc,myapps,sec,machines,time,toolbox") bad.Add("the bar: " + string.Join(",", FullView.NavBar())); if (FullView.SecOfForTest("machines") != "machines") bad.Add("no section of its own");
                    if (!Mate.Joined && (MyMachine.On || MyMachine.Level() != 3)) bad.Add("on without a collector"); foreach (var ip in new[] { "8.8.8.8", "172.32.0.1", "169.254.1.1" }) if (HomeNet.Here(IPAddress.Parse(ip))) bad.Add(ip + " taken for home");
                }
                finally { Cfg.Machines = was; Cfg.Nav = nav; } end(bad);
            });
            T("my machines: off, its page is the switch in Settings; Refresh is there only when it can ask", () =>
            {
                var bad = new List<string>(); bool was = Cfg.Machines; try
                {
                    Cfg.Machines = false; using (var v = new FullView(System.Drawing.SystemIcons.Application, M)) foreach (var p in new[] { "machines", "mcompare", "mdetail" }) { v.ShowPage(p); if (v.PageNow != "settings|My Machines") bad.Add(p + " opens " + v.PageNow); }
                    using (var b = new Bitmap(800, 600)) using (var g = Graphics.FromImage(b)) foreach (bool off in new[] { true, false }) { var said = new List<string>(); bool went = false, asked = false; var v = new MachinesView { Check = () => asked = true, Settings = off ? () => went = true : (Action)null }; v.Act = (r, n, go) => { said.Add(n); go(); }; v.Paint(g, 10, 10, 780); if (string.Join(",", said) != L.T(off ? "Open Settings" : "Refresh") || went != off || asked == off) bad.Add((off ? "off: " : "on: ") + string.Join(",", said)); }
                }
                finally { Cfg.Machines = was; } end(bad);
            });
            T("my machines: this PC's report says what was measured, and the page paints it in every language, wide and narrow", () =>
            {
                var bad = new List<string>(); var r = Report1.Clean(MyMachine.Report(M)); if (Report1.S(r, "name") == "" || Report1.L(r, "days").Count != 7 || Report1.S(r, "head") == "") bad.Add("the report: " + Json.Write(r)); int empty = Report1.L(r, "more").Sum(g => Report1.L(g, "r").Count(z => (string)((List<object>)z)[1] == "")); if (empty > 0) bad.Add(empty + " empty lines");
                Func<string, string, double, bool, int, object> one = (id, name, lv, late, days) => { var m = new Dictionary<string, object>(r); m["id"] = id; m["name"] = name; m["lv"] = lv; m["late"] = late; m["seen"] = Report1.At(DateTime.UtcNow.AddHours(-3)); m["head"] = lv > 0 ? "Drive C: is getting full" : "Everything is fine."; m["days"] = Enumerable.Range(0, days).Select(i => (object)Report1.Map("d", DateTime.Today.AddDays(i - days + 1).ToString("yyyy-MM-dd"), "l", (double)(i % 4))).ToList(); DateTime now0 = DateTime.UtcNow; m["strip"] = Report1.Map("from", Report1.At(Together.From(now0, 48)), "net", new string('0', 150) + (id == "b" ? "11" : "00") + new string('0', 40), "gw", new string('0', 150) + (id == "b" ? "11" : "00") + new string('0', 40), "load", new string('0', 192)); m["nums"] = Enumerable.Range(0, 30).Select(i => (object)Report1.Map("d", DateTime.Today.AddDays(i - 29).ToString("yyyy-MM-dd"), "v", new List<object> { 60.0 + i, 100.0 - 2 * i, 40.0, 10.0, null, 15.0 + i % 3, 2.0 })).ToList(); m["facts"] = Report1.Map("net", id == "b" ? 80.0 : 14.0, "wifi", id == "b" ? 31.0 : 70.0, "disk", 89.0, "free", 42.0, "cpu", 5.0, "mem", 41.0); m["more"] = new List<object> { Report1.Group("Heat, power and speed", new List<object> { Report1.Row("Heat", "52 \u00b0C"), Report1.Row("Supply voltage", "5.11 V") }), Report1.Group("Sensors", new List<object> { Report1.Row("Temperature", "21.4 \u00b0C") }) }; return m; };
                string lang = L.Code; Draw.Use(Draw.S > 0 ? Draw.S : 1); try
                {
                    foreach (var c in L.Languages.Select(z => z[0]))
                    {
                        L.Use(c); foreach (int w in new[] { 420, 1000 }) foreach (int page in new[] { 0, 1, 2 }) foreach (int kind in new[] { 0, 1, 2 }) using (var b = new Bitmap(w, 3000)) using (var g = Graphics.FromImage(b))
                            {
                                int acts = 0; var v = new MachinesView { Page = page, At = DateTime.UtcNow, Me = "a", All = kind == 0 ? null : Report1.Map("machines", kind == 1 ? new List<object> { one("", "pi", 0, false, 7) } : new List<object> { one("", "pi", 0, false, 30), one("a", "This one", 0, false, 7), one("b", "Laptop", 1, false, 7), one("c", "Away", 0, true, 7) }) }; v.Act = (q, n, go) => { acts++; if (q.Width <= 0 || q.X < -1 || q.Right > w + 1) bad.Add(c + " " + w + ": " + n + " is outside"); }; float h = v.Paint(g, 10, 10, w - 20); if (!(h > 60) || acts != (kind == 0 ? 1 : page == 0 ? kind == 1 ? 3 : 6 : page == 1 ? 8 : kind == 1 ? 2 : 5)) bad.Add(c + " " + w + " page " + page + " kind " + kind + ": height " + h + ", " + acts + " buttons"); if (kind == 2 && v.Level != 1) bad.Add("the worst is " + v.Level);
                            }
                    }
                }
                finally { L.Use(lang); } end(bad);
            });
            T("It felt slow: a router that was silent and is back is named, not the provider", () =>
            {
                Func<bool, List<PcRecord.Pt>> mk = router => Enumerable.Range(0, 24).Select(i => { bool off = i >= 13 && i < 21; return new PcRecord.Pt { T = DateTime.Now.AddSeconds(5 * (i - 24)), Cpu = 5, Mem = 40, Busy = 3, DiskMs = 1, Faults = 0, Perf = 100, Dpc = 0, Net = off ? double.NaN : 14, Lost = off, Gw = off && router ? double.NaN : 2, GwLost = off && router }; }).ToList();
                var a = PcRecord.Judge(mk(true), DateTime.Now); var b = PcRecord.Judge(mk(false), DateTime.Now); var bad = new List<string>(); if (a.Fix.Contains("provider") || !a.Text.Contains("router, or the way to it")) bad.Add(a.Text + " " + a.Fix); if (!b.Fix.Contains("provider") || b.Text.Contains("way to it")) bad.Add("the line itself: " + b.Text + " " + b.Fix); end(bad);
            });
            T("my machines: the comparison is worked out the same here as on the machine that collects, and a red health check is never called fine", () =>
            {
                var bad = new List<string>(); var now = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc); Func<string, string, string, object> m = (n, net, gw) => Report1.Map("name", n, "strip", Report1.Map("from", Report1.At(Together.From(now, 48)), "net", net.PadLeft(192, '0'), "gw", gw.PadLeft(192, '0'), "load", new string('0', 192))); var l = Together.Look(new List<object> { m("a", "0020000", "0000000"), m("b", "0020000", "0000000") }, now, 24); if (l.Count != 1 || l[0].Kind != "home" || l[0].Lv != 2) bad.Add("both out isn't the internet"); l = Together.Look(new List<object> { m("a", "0020000", "0020000"), m("b", "0000000", "0000000") }, now, 24); if (l.Count != 1 || l[0].Kind != "link" || l[0].Who != "a") bad.Add("one out is blamed on the home");
                var r = Report1.Clean(MyMachine.Report(M)); double lv = Report1.N(r, "lv"); var red = Report1.L(r, "more").Where(g => Report1.S(g, "n") == "Health checks").SelectMany(g => Report1.L(g, "r")).Any(z => ((List<object>)z)[2] is double && (double)((List<object>)z)[2] == 2 && (string)((List<object>)z)[0] != "Storage"); if (red && lv != 2) bad.Add("a red check, and it says " + Report1.S(r, "head")); if (Report1.L(r, "nums").Count == 0 || Report1.S(Report1.Get(r, "strip"), "net").Length != 192) bad.Add("no numbers to compare"); end(bad);
            });
        }
    }
}
