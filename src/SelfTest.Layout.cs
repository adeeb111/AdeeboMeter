// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 2 Dec (Windows test at 1250 x 950 and 125 %, about 1000 x 760): the narrow-window rules - the top line, wrapping second
    // lines, the tab row's height and the onboarding order
    static partial class SelfTest
    {
        static partial void LayoutTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("layout: the top line fits at 1000 px in every language, at 100, 125 and 150 % - nothing overlaps", () =>
            {
                var bad = new List<string>(); string was = L.Code; var saved = Draw.SaveFonts();
                try
                {
                    foreach (var lang in L.Languages)
                    {
                        Draw.RestoreFonts(saved); L.Use(lang[0]);
                        foreach (var sc in new[] { 1f, 1.25f, 1.5f })
                        {
                            Draw.Use(sc); Draw.UseLanguageFonts(); float S = Draw.S;
                            foreach (int lw in new[] { 984, 640 })   /* 640: the sitting test's 1024 px window beside the side bar */
                            {
                            int W = (int)(lw * S), logo = FullView.LogoEnd();
                            int back = (int)Math.Ceiling(Draw.Measure(L.T("Back to corner"), Draw.fBtn, 0).Width) + (int)(30 * S), dots = (int)(36 * S), theme = (int)(64 * S);
                            int restart = (int)Math.Ceiling(Draw.Measure(L.T("Restart"), Draw.fBody, 0).Width) + (int)(22 * S);
                            int lf = LangButton.WidthFor(lang[0], lang[1]), ls = LangButton.WidthFor(lang[0], LangButton.ShortName(lang[0]));
                            var names = new List<string> { L.T("My setup"), "My own view with a long name 30" };
                            foreach (var v in Views.BuiltIn) names.Add(L.T(v[1]));
                            foreach (var n in names)
                                foreach (int rw in new[] { 0, restart })
                                {
                                    int vn = ViewButton.WidthFor(n, Draw.fBody);
                                    var p = FullView.TopPlan(W, logo, back, dots, theme, lf, ls, vn, ViewButton.MinWidth(), rw);
                                    // left to right: logo, view, Restart, search, language, theme, the menu, Back - each starts after the last ends
                                    var edges = new List<int[]> { new[] { 0, logo - (int)(16 * S) }, new[] { p[5], p[5] + p[6] } };
                                    if (rw > 0 && p[7] >= 0) edges.Add(new[] { p[7], p[7] + rw });   /* -1: Restart gave way */
                                    if (rw > 0 && p[7] < 0 && lw == 984) bad.Add(lang[0] + " " + (int)(sc * 100) + "%: Restart hidden at a 984 px window");
                                    if (p[9] > 0) edges.Add(new[] { p[8], p[8] + p[9] });
                                    edges.Add(new[] { p[3], p[3] + p[4] }); edges.Add(new[] { p[2], p[2] + theme }); edges.Add(new[] { p[1], p[1] + dots }); edges.Add(new[] { p[0], p[0] + back });
                                    /* 640: too narrow to promise the whole line - only that a Restart still shown never sits over the language */
                                    if (lw == 640) { if (rw > 0 && p[7] >= 0 && p[7] + rw > p[3]) bad.Add(lang[0] + " " + (int)(sc * 100) + "% \"" + n + "\": Restart over the language at 640 px"); continue; }
                                    for (int i = 1; i < edges.Count; i++) if (edges[i][0] < edges[i - 1][1]) { bad.Add(lang[0] + " " + (int)(sc * 100) + "% \"" + n + "\"" + (rw > 0 ? " +Restart" : "") + ": piece " + i + " starts at " + edges[i][0] + ", the one before ends at " + edges[i - 1][1]); break; }
                                    if (edges[edges.Count - 1][1] > W) bad.Add(lang[0] + " " + (int)(sc * 100) + "%: Back runs off the edge");
                                    if (p[6] < Math.Min(vn, ViewButton.MinWidth()) && (lw == 984 || (rw > 0 && p[7] >= 0))) bad.Add(lang[0] + ": the view button squeezed below its minimum" + (lw == 984 ? "" : " while Restart still showed"));
                                }
                            }
                        }
                    }
                }
                finally { L.Use(was); Draw.RestoreFonts(saved); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad.Distinct().Take(6)) + (bad.Count > 6 ? " (+" + (bad.Count - 6) + " more)" : ""));
            });
            T("layout: the top line gives up the search box, then the language name, before the view name is cut", () =>
            {
                float S = Draw.S; int big = (int)(2000 * S), lf = (int)(190 * S), ls = (int)(90 * S), vn = (int)(200 * S);
                Func<int, int[]> plan = w => FullView.TopPlan(w, (int)(200 * S), (int)(150 * S), (int)(36 * S), (int)(64 * S), lf, ls, vn, ViewButton.MinWidth(), 0);
                var p = plan(big);
                if (p[9] < (int)(140 * S) || p[4] != lf || p[6] != vn) throw new InvalidOperationException("a wide window should keep everything whole");
                for (int w = big; w > (int)(700 * S); w -= 4)
                {
                    p = plan(w);
                    if (p[4] == ls && p[9] > (int)(36 * S)) throw new InvalidOperationException("the language was shortened while the search was still a box at " + w);
                    if (p[6] < vn && (p[4] != ls || p[9] != 0)) throw new InvalidOperationException("the view name was cut before the search and language gave way at " + w);
                }
            });
            T("layout: a wrapping tab row is as tall as the rows it uses", () =>
            {
                var three = new List<Size> { new Size(100, 42), new Size(100, 42), new Size(100, 42) };
                if (FullView.FlowHeight(300, three) != 42) throw new InvalidOperationException("three tabs that fit exactly took more than one row");
                if (FullView.FlowHeight(299, three) != 84) throw new InvalidOperationException("the third tab didn't start a second row");
                if (FullView.FlowHeight(150, three) != 126) throw new InvalidOperationException("one tab a row: three rows");
                if (FullView.FlowHeight(50, new List<Size> { new Size(100, 42) }) != 42) throw new InvalidOperationException("a tab wider than the row is still one row");
                if (FullView.FlowHeight(500, new List<Size>()) != 0) throw new InvalidOperationException("no tabs, no height");
            });
            T("layout: the Esc tip waits for setup and the welcome, on every page", () =>
            {
                if (FullView.TipDue(false, 0, false)) throw new InvalidOperationException("tip due before setup");
                if (FullView.TipDue(false, 4, false)) throw new InvalidOperationException("tip due with setup still open (welcome turned off in Settings)");
                if (FullView.TipDue(true, 0, false) || FullView.TipDue(true, 3, false)) throw new InvalidOperationException("tip due during the welcome");
                if (!FullView.TipDue(true, 4, false)) throw new InvalidOperationException("tip not due after Done");
                if (FullView.TipDue(true, 4, true)) throw new InvalidOperationException("tip due again after Got it");
            });
            T("plain pages: what is said follows what was measured - a problem is never fine, nothing measured is never smooth", () =>
            {
                double no = double.NaN;
                if (FullView.CallLv(no, 1, 0) != 3 || FullView.GameLv(20, 1, no) != 3) throw new InvalidOperationException("not measured was judged");
                if (FullView.CallLv(20, 5, 0) != 0 || FullView.CallLv(20, 5, 1.5) != 1 || FullView.CallLv(20, 60, 0) != 2) throw new InvalidOperationException("video calls: wrong level");
                if (FullView.GameLv(20, 5, 0) != 0 || FullView.GameLv(80, 5, 0) != 1 || FullView.GameLv(200, 5, 0) != 2) throw new InvalidOperationException("games: wrong level");
                if (FullView.CarePlain(new[] { 6, 0, 1, 0, 0 }, 7, false) == FullView.CarePlain(new[] { 7, 0, 0, 0, 0 }, 7, false)) throw new InvalidOperationException("a problem read as fine");
                if (FullView.CarePlain(new[] { 0, 0, 0, 7, 0 }, 7, false) == FullView.CarePlain(new[] { 7, 0, 0, 0, 0 }, 7, false)) throw new InvalidOperationException("an unchecked PC read as fine");
                foreach (var id in new[] { "check", "pc", "myapps", "sec", "time", "gamer", "stream", "trade", "ai" }) if (!FullView.IsSum(FullView.FirstPage(id))) throw new InvalidOperationException(id + " doesn't open on its Summary");
                var now = DateTime.Now; var al = new List<Storage.App> { new Storage.App { Name = "Big", Install = "x", RegKb = 9000 }, new Storage.App { Name = "Odd", Install = "y", RegKb = 10 }, new Storage.App { Name = "No size, no folder" } };
                var us = new Dictionary<string, FullView.AppUse> { { FullView.AppKey(al[1]), new FullView.AppUse { Look = true, Lv = 1, Why = "why", Last = now } } }; var st = new List<Startup.Item> { new Startup.Item { Name = "A" }, new Startup.Item { Name = "B", Off = true } };
                var sm = FullView.AppsSayOf(al, st, us, now.AddDays(-5), now); if (sm.N != 2 || sm.Top != "Big" || sm.Look != 1 || sm.LookName != "Odd" || sm.Start != 1 || sm.Week != 1 || sm.Full) throw new InvalidOperationException("My Apps' counts: " + sm.N + " " + sm.Top + " " + sm.Look + " " + sm.LookName + " " + sm.Start + " " + sm.Week);
                if (FullView.AppsSayOf(al, null, null, now, now).Use) throw new InvalidOperationException("no use kept, yet judged");
                foreach (var t in Knowledge.Learn()) { var ls = FullView.LessonSteps(t); if (ls[0] != "idea" || ls.Count < 3) throw new InvalidOperationException("lesson " + t.Id + " has " + ls.Count + " steps"); if (FullView.LessonMsgs(t["ladder"]).Any(m => m[2] == "")) throw new InvalidOperationException("lesson " + t.Id + ": a message without words"); }
                if (FullView.DownTime(50, 100).IndexOf("67", StringComparison.Ordinal) < 0) throw new InvalidOperationException("50 GB at 100 Mb/s: " + FullView.DownTime(50, 100));
            });
            T("titles in capitals become sentences: e.g. stays e.g.", () => { foreach (var z in new[] { new[] { "HOW AN ADDRESS SPLITS - E.G. A HOME NETWORK", "How an address splits - e.g. a home network" }, new[] { "ONE THING. THEN ANOTHER", "One thing. Then another" }, new[] { "IS IT FAST? YES", "Is it fast? Yes" } }) if (Kit.Sent(z[0]) != z[1] && L.Code == "en") throw new InvalidOperationException(Kit.Sent(z[0])); });
            T("is this PC up to it: a game, a film and a trade each have their own limits, and the weaker of PC and internet leads", () =>
            {
                Func<string, PcFit.In, string> ask = (use, x) => string.Join(" ", PcFit.Judge(use, x).Select(f => f.Id + f.Lv + (f.Soft ? "s" : ""))); var bad = new List<string>();
                Action<string, string, string> want = (what, got, exp) => { if (got != exp) bad.Add(what + ": " + got + ", wanted " + exp); };
                want("nothing read", ask("game", new PcFit.In()), ""); want("cpu 65, a game", ask("game", new PcFit.In { Cpu = 65 }), "cpu1"); want("cpu 65, a film", ask("video", new PcFit.In { Cpu = 65 }), ""); want("cpu 90 while playing", ask("game", new PcFit.In { Cpu = 90, Playing = true }), "");
                want("cpu 90, a game", ask("game", new PcFit.In { Cpu = 90, Mem = 86 }), "cpu2 mem1"); want("the card used by something else", ask("game", new PcFit.In { GpuBusy = 60 }), "gpu1"); want("the card used by the game", ask("game", new PcFit.In { GpuBusy = 90, Playing = true }), ""); want("the card doesn't matter to a trade", ask("trade", new PcFit.In { GpuBusy = 99, GpuHot = true, GpuMem = 99 }), "");
                want("a restart matters to a trade", ask("trade", new PcFit.In { Restart = true, Clock = 1 }), "clock1 restart1"); want("and is only a line for a game", ask("game", new PcFit.In { Restart = true, Parts = 1 }), "restart1s parts1s"); want("on battery", ask("game", new PcFit.In { Unplugged = true, Battery = 60 }) + ask("video", new PcFit.In { Unplugged = true, Battery = 60 }), "power1"); want("low battery", ask("trade", new PcFit.In { Unplugged = true, Battery = 8 }), "battery2");
                Func<int, int, bool, bool> leads = (net, lv, soft) => PcFit.PcLeads(net, new PcFit.Find { Lv = lv, Soft = soft }); if (!leads(0, 1, false) || leads(0, 1, true) || leads(1, 1, false) || !leads(1, 2, false) || leads(2, 2, false) || leads(3, 1, false) || !leads(3, 2, false) || PcFit.PcLeads(0, null)) bad.Add("who leads");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("streaming and your line in the soft run: the evenings, the most carried, and the line's level", () =>
            {
                var d = new PageKeep.StreamDay(); Func<int, double, double, double, double[]> row = (h, down, net, loss) => { var r = new double[History.Cols]; r[0] = h * 3600; r[4] = down; r[6] = net; r[11] = loss; return r; };
                PageKeep.StreamAdd(d, new List<double[]> { row(3, 48, 900, 50), row(18, 2, 20, 0), row(20, double.NaN, 300, 0), row(22, 1, 20, 5), row(23, 1, 900, 0), row(19, 1, double.NaN, double.NaN) });
                if (d.Best != 48 || d.EvMin != 3 || d.EvBad != 2) throw new InvalidOperationException("evenings: " + d.Best + " " + d.EvMin + " " + d.EvBad);
                Func<double, int, int, int> lv = (ms, tried, lost) => PageKeep.LineLv(new PageKeep.LineDay { Ms = ms, Tried = tried, Lost = lost }); string s = string.Join(",", new[] { lv(24, 10, 0), lv(200, 10, 0), lv(24, 10, 1), lv(24, 10, 3), lv(400, 10, 0), lv(-1, 10, 10), lv(-1, 0, 0) }); if (s != "0,1,1,2,2,2,3") throw new InvalidOperationException("line: " + s);
                var k = PageKeep.Unrow<PageKeep.LineDay>(new ToolMemory.Res { Id = "page:line", At = DateTime.Now, Rows = PageKeep.Rows(new PageKeep.LineDay { Host = "a.b", Ms = 12.5, Tried = 10, Lost = 1 }) }); if (k == null || k.Host != "a.b" || k.Ms != 12.5 || k.Lost != 1) throw new InvalidOperationException("the kept line doesn't come back");
                using (var m = Menus.Make()) { m.Items.Add("x"); Menus.LetGo(m); }
            });
            T("layout: page headers and tiles wrap a long second line instead of cutting it", () =>
            {
                using (var bmp = new Bitmap(10, 10)) using (var g = Graphics.FromImage(bmp))
                {
                    float S = Draw.S; string longHint = "What changed on this PC (updates, drivers, apps, settings), next to how each day went. It names a suspect and shows why.";
                    float y1 = Kit.Header(g, 0, 0, 900 * S, "story", "A page of its own", "Short", "home");
                    float y2 = Kit.Header(g, 0, 0, 420 * S, "story", "A page of its own", longHint, "home");
                    if (Math.Abs(y1 - 50 * S) > 0.5f) throw new InvalidOperationException("a one-line header changed height: " + y1);
                    if (y2 <= y1 + 1) throw new InvalidOperationException("a long status line didn't take a second line");
                    if (Kit.LinesOf(g, longHint, Draw.fSmall, 420 * S - 45 * S, 2) != 2) throw new InvalidOperationException("LinesOf: the long line should take two");
                    if (Kit.LinesOf(g, "Short", Draw.fSmall, 400 * S, 3) != 1) throw new InvalidOperationException("LinesOf: a short line is one");
                    if (Kit.TileHeight(g, 260 * S, "memory, disk, startup, crashes, drivers, updates and more", 76 * S) < 76 * S) throw new InvalidOperationException("a tile got shorter than its minimum");
                    if (Kit.TileHeight(g, 600 * S, "Short", 76 * S) != 76 * S) throw new InvalidOperationException("a short hint grew its tile");
                }
            });
        }
    }
}
