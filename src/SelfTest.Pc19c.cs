// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 19 Dec PC review fixes - core, settings, phones, assistants
    static partial class SelfTest
    {
        static partial void Pc19cTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("pc19: a phone paired under 1.1.8 (no last-used date) isn't forgotten at the upgrade", () =>
            {
                var bad = new List<string>(); var now = DateTime.UtcNow;
                if (!RemotePhones.NeedsLast(new[] { "id", "Phone", "key", "2026-01-01T00:00:00Z" })) bad.Add("a 1.1.8 row isn't seen as needing a date");
                if (RemotePhones.NeedsLast(new[] { "id", "Phone", "key", "2026-01-01T00:00:00Z", "2026-12-01T00:00:00Z" })) bad.Add("a 1.1.9 row is migrated again");
                if (RemotePhones.Expired(new RemotePhones.P { Added = now.AddDays(-90), Last = now }, now)) bad.Add("given today's date, still expired");
                if (!RemotePhones.Expired(new RemotePhones.P { Added = now.AddDays(-90), Last = now.AddDays(-31) }, now)) bad.Add("31 days unused isn't expired");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: assistants - home names, short number forms and ranges blocked; unresolved names not waved through", () =>
            {
                var bad = new List<string>(); bool homeWas = Cfg.McpHome; var resWas = AppTools.Resolve;
                try
                {
                    Cfg.McpHome = false;
                    AppTools.Resolve = h => h == "router" ? new[] { System.Net.IPAddress.Parse("192.168.1.1") } : h == "nas" ? new[] { System.Net.IPAddress.Parse("192.168.1.20") } : h == "example.com" ? new[] { System.Net.IPAddress.Parse("93.184.216.34") } : new System.Net.IPAddress[0];
                    foreach (var t in new[] { "localhost", "router", "nas", "127.1", "2130706433", "0x7f000001", "0177.0.0.1", "10.0.0.0/24", "8.0.0.0/6", "0.0.0.0/0", "[::1]/128", "http://127.1/x", "typo-name.example" })
                        if (AppTools.HomeBlocked(t, true) == null) bad.Add("input not blocked: " + t);
                    foreach (var t in new[] { "google", "fast", "30", "0.5", "1.5", "8.8.8.0/24", "example.com", "v1.2", "" })
                        if (AppTools.HomeBlocked(t, true) != null) bad.Add("input blocked: " + t);
                    if (AppTools.HomeBlocked("typo-name.example") == null) bad.Add("an unresolved destination was allowed");
                    if (AppTools.HomeBlocked("router") == null) bad.Add("a single-label destination was allowed");
                    if (AppTools.HomeBlocked("example.com") != null) bad.Add("a public destination was blocked");
                    var a = AppTools.InetAton("127.1"); if (a == null || a.ToString() != "127.0.0.1") bad.Add("127.1 = " + a);
                    a = AppTools.InetAton("0x7f000001"); if (a == null || a.ToString() != "127.0.0.1") bad.Add("0x7f000001 = " + a);
                    a = AppTools.InetAton("0177.0.0.1"); if (a == null || a.ToString() != "127.0.0.1") bad.Add("0177.0.0.1 = " + a);
                    foreach (var t in new[] { "1.2.3.4.5", "256.1", "08", "0x", "1..2" }) if (AppTools.InetAton(t) != null) bad.Add("read as an address: " + t);
                    Cfg.McpHome = true;
                    if (AppTools.HomeBlocked("127.1", true) != null) bad.Add("allowed, still blocked");
                }
                finally { Cfg.McpHome = homeWas; AppTools.Resolve = resWas; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: settings held at start - a later save keeps the file and adds only this run's changes", () =>
            {
                var bad = new List<string>();
                string m = AppCtx.MergeHeld("autostart=1\r\ntheme=dark\r\nlang=fr\r\nwidget=1\r\nfoo=7\r\n", "autostart=0\r\ntheme=auto\r\nlang=en\r\nwidget=1\r\n", "autostart=0\r\ntheme=auto\r\nlang=en\r\nwidget=0\r\nnewkey=2\r\n");
                var lines = m.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).ToList();
                foreach (var want in new[] { "autostart=1", "theme=dark", "lang=fr", "foo=7", "widget=0", "newkey=2" }) if (!lines.Contains(want)) bad.Add("missing " + want);
                if (lines.Count(l => l.StartsWith("widget=", StringComparison.Ordinal)) != 1) bad.Add("widget twice");
                if (lines.Contains("theme=auto") || lines.Contains("lang=en")) bad.Add("a default went over the real file");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad) + " :: " + m.Replace("\r\n", " | "));
            });
            T("pc19: start with Windows shows on only when the Run key starts this copy", () =>
            {
                var bad = new List<string>();
                if (!AppCtx.RunKeyIsMe("\"C:\\Apps\\AdeeboMeter.exe\"", "c:\\apps\\adeebometer.exe")) bad.Add("this copy not recognised");
                if (AppCtx.RunKeyIsMe("\"C:\\Users\\x\\AppData\\Local\\AdeeboMeter\\1.1.9\\AdeeboMeter.exe\"", "C:\\Downloads\\AdeeboMeter.exe")) bad.Add("another copy read as this one");
                if (AppCtx.RunKeyIsMe(null, "C:\\a.exe") || AppCtx.RunKeyIsMe("", "C:\\a.exe")) bad.Add("no entry read as on");
                if (AppCtx.StartKeeper("C:\\new\\AdeeboMeter.exe", true, "1.1.9.0", "1.1.8.0", false) == null) bad.Add("a newer copy's entry isn't explained");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: the widget stops redrawing after 3 draws that placed nothing", () =>
            {
                var bad = new List<string>(); int f = 0;
                for (int i = 0; i < 3; i++) if (AppCtx.KeyAfterDraw(true, "s", ref f) != "") bad.Add("try " + (i + 1) + " gave up early");
                if (AppCtx.KeyAfterDraw(true, "s", ref f) != "s") bad.Add("still retrying after 3");
                if (AppCtx.KeyAfterDraw(false, "s2", ref f) != "s2" || f != 0) bad.Add("a good draw doesn't reset");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: on battery the 2 minutes after a wake keep their pace", () =>
            {
                var bad = new List<string>();
                if (Monitor.BatteryPace(1, 3, true) != 1) bad.Add("wake step slowed");
                if (Monitor.BatteryPace(30, 2, false) != 60) bad.Add("battery not slowed");
                if (Monitor.BatteryPace(30, 1, false) != 30) bad.Add("plugged in slowed");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: font families are made once, not per paint", () =>
            {
                var bad = new List<string>();
                using (var f0 = Draw.FaceFont("windows", 15)) { }
                int n = Draw.FamCacheCount;
                for (int i = 0; i < 5; i++) using (var f = Draw.FaceFont("windows", 15)) { }
                if (Draw.FamCacheCount != n) bad.Add("cache grew " + n + " -> " + Draw.FamCacheCount);
                if (!ReferenceEquals(Draw.UiFamilyName(), Draw.UiFamilyName())) bad.Add("a new family per call");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
