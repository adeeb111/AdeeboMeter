using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // QA round (29 Nov), core: Home, Network Doctor, PC Care, the adware check, History, Sports, setup, navigation
    static partial class SelfTest
    {
        static partial void CoreTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("core: every Regex has a match timeout by default (ReDoS guard)", () =>
            {
                var t = new System.Text.RegularExpressions.Regex("x").MatchTimeout;
                if (t != Program.RegexTimeout) throw new InvalidOperationException("default regex timeout is " + t + ", not " + Program.RegexTimeout);
                // hunters17 CORE-L7: and a runaway pattern really stops (catastrophic backtracking, no timeout given)
                var sw = System.Diagnostics.Stopwatch.StartNew(); bool stopped = false;
                try { System.Text.RegularExpressions.Regex.IsMatch(new string('a', 40) + "!", "^(a+)+$"); } catch (System.Text.RegularExpressions.RegexMatchTimeoutException) { stopped = true; }
                if (!stopped || sw.Elapsed > Program.RegexTimeout + TimeSpan.FromSeconds(5)) throw new InvalidOperationException("a runaway regex wasn't stopped by the default timeout (" + sw.Elapsed.TotalSeconds.ToString("0.0") + " s)");
            });
            T("core: the widget trace file rolls at 256 KB like the log, not grow forever", () =>
            {
                bool was = Program.WidgetTrace;
                string p = System.IO.Path.Combine(Program.WriteDir, "widget-trace.txt");
                string old = p + ".1";
                try
                {
                    Program.WidgetTrace = true;
                    System.IO.File.WriteAllText(p, new string('x', 300 * 1024));
                    AppCtx.Trace("test line");
                    if (new System.IO.FileInfo(p).Length > 256 * 1024) throw new InvalidOperationException("widget-trace.txt is " + new System.IO.FileInfo(p).Length + " bytes after a write: no roll");
                }
                finally
                {
                    Program.WidgetTrace = was;
                    try { System.IO.File.Delete(p); if (System.IO.File.Exists(old)) System.IO.File.Delete(old); } catch (System.IO.IOException) { }
                }
            });
            T("core: the Doctor and Update Break pick the same suspect - among equals the earliest (CORE-M1)", () =>
            {
                Func<int, bool, int, UpdateBreak.Finding> f = (lv, stayed, day) => new UpdateBreak.Finding { Lv = lv, Stayed = stayed, Strong = lv == 2, Step = true, C = new UpdateBreak.Change { T = new DateTime(2026, 11, day, 9, 0, 0), What = "d" + day } };
                var a = f(2, true, 10); var b = f(2, true, 12); var c = f(1, true, 8); var d = f(3, false, 5);
                var w = UpdateBreak.Worst(new[] { b, c, a, d });
                if (w != a) throw new InvalidOperationException("picked " + (w == null ? "none" : w.C.What) + ", not the earliest of the two strong ones");
                if (UpdateBreak.Worst(new[] { d }) != null) throw new InvalidOperationException("a 'not enough History' finding was picked");
                var e = f(2, false, 9); if (UpdateBreak.Worst(new[] { e, b }) != b) throw new InvalidOperationException("stayed should come before earlier");
            });
            T("core: adware check knows real search engines, not lookalikes (CORE-M4)", () =>
            {
                foreach (var h in new[] { "google.com", "www.google.com", "www.google.co.uk", "google.de", "google.com.br", "www.bing.com", "duckduckgo.com", "search.yahoo.com", "yahoo.co.jp", "yandex.ru", "yandex.com.tr", "search.brave.com", "kagi.com" })
                    if (!Unwanted.KnownSearchHost(h)) throw new InvalidOperationException(h + " should be known");
                foreach (var h in new[] { "evilgoogle.com", "google.evil.com", "google.com.evil.net", "notbing.com", "bing.com.evil.org", "mysearch.brave.com.evil.io", "yahoo.search-hijack.net", "duckduckgo.com-search.top", "" })
                    if (Unwanted.KnownSearchHost(h)) throw new InvalidOperationException("'" + h + "' passed as a known search engine");
            });
            T("core: the Doctor's diff sees the second router on an adapter (CORE-ML10)", () =>
            {
                var a = new List<string> { "Router | Wi-Fi | 192.168.1.1", "Router | Wi-Fi | 10.0.0.1", "App | Foo | 1.0" };
                var b = new List<string> { "Router | Wi-Fi | 192.168.1.1", "Router | Wi-Fi | 10.0.0.9", "App | Foo | 1.1" };
                var d = Doctor.Diff(a, b);
                if (!d.Contains("~ Router | Wi-Fi | 10.0.0.1 -> 10.0.0.9")) throw new InvalidOperationException("second router change missed: " + string.Join(" / ", d));
                if (!d.Contains("~ App | Foo | 1.0 -> 1.1") || d.Count != 2) throw new InvalidOperationException("diff: " + string.Join(" / ", d));
                var c = new List<string> { "Router | Wi-Fi | 192.168.1.1" };
                var d2 = Doctor.Diff(a, c);
                if (d2.Count != 2 || !d2.Contains("- Router | Wi-Fi | 10.0.0.1") || !d2.Contains("- App | Foo | 1.0")) throw new InvalidOperationException("a router that went: " + string.Join(" / ", d2));
            });
            T("core: a cleanup under 1 MB says KB, never 0 MB (CORE-ML1)", () =>
            {
                string s = CareFix.Size(500 * 1024); if (s != "500 KB") throw new InvalidOperationException("500 KB came out as " + s);
                if (!CareFix.Size(5L << 20).EndsWith(" MB", StringComparison.Ordinal) || !CareFix.Size(3L << 30).EndsWith(" GB", StringComparison.Ordinal)) throw new InvalidOperationException("MB / GB broke");
            });
            T("core: History's event trim keeps the evening of a very busy day (CORE-ML12)", () =>
            {
                var day = new DateTime(2026, 11, 1); int n = 0;
                Func<int, int, KeyValuePair<int, Timeline.Ev>> ev = (lv, sec) => new KeyValuePair<int, Timeline.Ev>(n++, new Timeline.Ev { T = day.AddSeconds(sec), Lv = lv, Kind = "x", Text = "" });
                var probs = new List<KeyValuePair<int, Timeline.Ev>>(); var rest = new List<KeyValuePair<int, Timeline.Ev>>();
                for (int i = 0; i < 2000; i++) rest.Add(ev(0, 60000 + i));   /* the newest 2,000 of a long day (the queue keeps only these) */
                probs.Add(ev(2, 70000));
                var l = History.TrimEvents(probs, rest);
                if (l.Count != 2000 || l.Count(z => z.Lv >= 2) != 1) throw new InvalidOperationException("kept " + l.Count + ", problems " + l.Count(z => z.Lv >= 2));
                if (l.Last().Lv != 2 || l[0].T != day.AddSeconds(60001)) throw new InvalidOperationException("not the newest, or not in the file's order");
                var few = History.TrimEvents(new List<KeyValuePair<int, Timeline.Ev>> { ev(2, 5) }, new List<KeyValuePair<int, Timeline.Ev>> { ev(0, 1), ev(0, 9) });
                if (few.Count != 3) throw new InvalidOperationException("a small day lost events");
            });
        }
    }
}
