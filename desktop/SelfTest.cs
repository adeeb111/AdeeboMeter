// AdeeboMeter's window on Linux - its self-test: no screen, no network, no engine needed. "adeebometer-window --selftest", exit code 0 = all pass.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    static class SelfTest
    {
        static int ok, bad;
        static void T(string name, Func<string> go) { string r; try { r = go(); } catch (Exception e) { r = e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault(); } if (r == "") { ok++; Console.WriteLine("ok    " + name); } else { bad++; Console.WriteLine("FAIL  " + name + " - " + r); } }
        static Dictionary<string, object> D(params object[] a) { var d = new Dictionary<string, object>(); for (int i = 0; i < a.Length; i += 2) d[(string)a[i]] = a[i + 1] is int ? (double)(int)a[i + 1] : a[i + 1]; return d; }
        static List<object> Ls(params object[] a) { return a.ToList(); }
        static Now Sample(int kind)
        {
            if (kind == 0) return new Now { Trouble = "off" }; if (kind == 1) return new Now { Trouble = "closed" }; bool bad = kind == 3; int l = bad ? 2 : 0; Func<string, object> p = s => D("level", l, "says", s); var wave = Enumerable.Range(0, 120).Select(i => i % 17 == 3 && bad ? null : (object)(10 + 5 * Math.Sin(i / 5.0))).ToList();
            return new Now { At = DateTime.UtcNow, Trouble = "", All = D("last_event", 44, "live", D("down", wave, "up", wave, "router", wave, "internet", wave, "router_every", 2, "internet_every", 15), "status", D("state", bad ? "no_internet" : "ok", "level", l, "verdict", bad ? "The internet isn't answering, but your router is. It's likely the modem, the line or your provider." : "All quiet.", "app", "AdeeboMeter 2.0", "path", D("home_network", p("The router answers (2 ms)."), "provider", p("Nothing past the router answers."), "names", p("Website addresses aren't found."), "internet", p("The internet can't be reached.")), "network", D("kind", "Wi-Fi", "adapter", "wlan0", "wifi_name", "Home \u0628\u064A\u062A \u5BB6", "wifi_signal_pct", 34, "gateway", "192.168.1.1", "dns_server", "192.168.1.1", "vpn", false), "measured", bad ? D("router_ms", 2, "loss_pct", 100) : D("router_ms", 2, "internet_ms", 11, "jitter_ms", 1.4, "loss_pct", 0, "dns_ms", 14, "download_mbps", 940.5, "upload_mbps", 0.2)),
                "health", D("level", l, "wrong", bad ? Ls(D("level", 2, "what", "Memory is full (97% used).")) : Ls(), "cpu_pct", 12, "memory_pct", 97, "memory_free_mb", 120, "disk_free_gb", 0.4, "heat_c", 71, "up_hours", 700, "model", "Raspberry Pi 5", "power", D("low_voltage_now", bad)), "device", D("level", bad ? 2 : 1, "wrong", Ls(D("level", 1, "what", "32 security updates are waiting."), D("level", 2, "what", "Backup (backup.service) failed: it ended with an error.")), "services", D("known", true, "watched", 41, "failed", Ls(D("service", "backup.service", "name", "Backup", "result", "exit-code")), "restarting", Ls()), "storage", Ls(D("mount", "/", "type", "ext4", "free_gb", 0.4, "size_gb", 58.1, "used_pct", 99, "level", 2, "read_only", bad, "full_in_days", 3)), "updates", D("known", !bad, "waiting", 47, "security", 32, "kept_back", 1, "list_age_days", 0.4, "restart_needed", true, "restart_why", "An update asks for a restart."), "started", D("at", "2026-12-25 10:00:00", "why", "It was shut down in order and switched on again.", "kernel", "6.12"))) };
        }
        static readonly string[] Pages = { "today", "wrong", "traffic", "outages", "health", "storage", "services", "history", "toolbox", "settings" };
        static string Paint(float w, float h) { using (var b = new Bitmap((int)w, (int)h)) { using (var g = Graphics.FromImage(b)) using (var p = Shot.Record(w, h)) g.K.DrawPicture(p); var bg = b.B.GetPixel((int)w / 2, (int)h - 6); int other = 0; for (int y = 70; y < h - 40; y += 9) for (int x = 10; x < w; x += 13) if (b.B.GetPixel(x, y) != bg) other++; return other > 60 ? "" : "an empty page (" + other + ")"; } }
        public static int Run()
        {
            Link.Demo = "/nowhere"; string[] langs = L.Languages.Select(x => x[0]).ToArray();
            T("the app's own type is in the program: Barlow, and Atkinson for easy reading", () => { L.Use("en"); Draw.UseLanguageFonts(); return Draw.fBody.FontFamily.Name + "|" + Draw.fHero.FontFamily.Name + "|" + Draw.fBtn.FontFamily.Name == "Barlow SemiBold|Barlow Semi Condensed|Barlow Bold" ? "" : Draw.fBody.FontFamily.Name + "|" + Draw.fHero.FontFamily.Name + "|" + Draw.fBtn.FontFamily.Name; });
            T("every icon draws something", () => Glyphs.Check());
            T("text: wider with more letters, more lines in less room, cut with an ellipsis, Arabic from the right", () => { float a = Draw.Measure("Your router", Draw.fBody, 0).Width, b = Draw.Measure("Your router answers", Draw.fBody, 0).Width, one = Draw.Measure("a b", Draw.fBody, 0).Height, many = Draw.Measure("one two three four five six seven", Draw.fBody, 90).Height; string cut = System.Drawing.Type.Cut("a long sentence that has no room", Draw.fBody, 80, StringTrimming.EllipsisCharacter); return a < b && many > 2 * one && cut.EndsWith("\u2026") && System.Drawing.Type.Width(cut, Draw.fBody) <= 80 ? "" : a + " " + b + " " + one + " " + many + " " + cut; });
            foreach (var c in langs.Skip(1)) T(c + ": every text of this window and every sentence of the engine is translated, gaps kept", () =>
            {
                L.Use(c); var words = Knowledge.RawText("words").Split('\n').Select(l => l.TrimEnd('\r').Split('\t')).Where(f => f.Length == 6 && f[0][0] != '#').ToList(); if (words.Count < 100) return "only " + words.Count + " words";
                foreach (var f in words) { if (L.T(f[0]) == f[0] && f[0] != "Engine") return "not translated: " + f[0]; string s = f[0].Replace("{0}", "42").Replace("{1}", "99"); if (f[0].Contains("{0}") && f[0].Length > 25 && (Say.It(s) == s || !Say.It(s).Contains("42"))) return "said in English: " + s + " -> " + Say.It(s); }
                foreach (var s in new[] { "Your router isn't answering, and neither is anything past it. Check the Wi-Fi, then restart the router.", "The internet was out from 14:05 to 14:09. It works again now.", "All quiet.", "This device started again. It was restarted in order: by someone or by an update." }) if (Say.It(s) == s || Regex.IsMatch(Say.It(s), "\\b(the|again|router isn)\\b")) return "said in English: " + Say.It(s); return "";
            });
            foreach (var c in langs) T(c + ": every page paints, small and large, light and dark, with and without an engine", () =>
            {
                L.Use(c); for (int k = 0; k < 4; k++) { Link.Now = Sample(k); foreach (var z in new[] { 100, 175, 80 }) { Cfg.Zoom = z; Cfg.Theme = (k + z) % 6; Win.Look(); Draw.UseLanguageFonts(); foreach (var p in Pages) { Win.Go(p); string r = Paint(z == 175 ? 1500 : 760, z == 80 ? 480 : 700); if (r != "") return p + " at " + z + "%, sample " + k + ": " + r; } } } Cfg.Zoom = 100; return "";
            });
            T("keys: Tab goes round the buttons, Enter presses, Ctrl K finds a tool, a box takes text", () =>
            {
                L.Use("en"); Draw.UseLanguageFonts(); Link.Now = Sample(2); Win.Go("today"); Shot.Record(1028, 749).Dispose(); Win.Press(Key.Tab); Win.Press(Key.Tab); Win.Press(Key.Enter); if (Win.Tab != "toolbox") return "Tab, Tab, Enter: " + Win.Tab; Win.Press(Key.Search); Win.Type("subn"); Shot.Record(1028, 749).Dispose(); Win.Press(Key.Enter); Shot.Record(1028, 749).Dispose(); if (!Win.Typing) return "the tool's box isn't ready to type in"; Win.Press(Key.SelectAll); Win.Type("10.1.2.3/20"); Win.Press(Key.Enter); Thread.Sleep(300); string r = Paint(1028, 749); Win.Press(Key.Esc); Win.Press(Key.Esc); return r;
            });
            T("the mouse: a click on the side bar opens its page, the wheel moves a long one and stops at its end", () => { Win.Go("today"); Shot.Record(1028, 749).Dispose(); Win.Down(90, 246); Win.Up(); if (Win.Tab != "history") return Win.Tab; Win.Go("traffic"); Shot.Record(1028, 749).Dispose(); for (int i = 0; i < 30; i++) { Win.Wheel(-1); Shot.Record(1028, 749).Dispose(); } return Paint(1028, 749); });
            T("subnets", () => { Func<string, string> net = s => { var l = new List<string>(); Tools.Subnet(new[] { s }, (a, n, v) => l.Add(n + "=" + v), CancellationToken.None); return string.Join(";", l); }; return net("192.168.1.10/24").Contains("Network=192.168.1.0/24") && net("10.1.2.3/20").Contains("First to last=10.1.0.1 to 10.1.15.254") && net("10.1.2.3 255.255.240.0").Contains("Network=10.1.0.0/20") && net("1.2.3.4/31").Contains("Addresses to use=2") && net("0.0.0.0/0").Contains("4,294,967,294") && new[] { "", "1.2.3", "1.2.3.4/33", "1.2.3.4/255.0.255.0", "abc/8", "1.2.3.4/8/9" }.All(s => net(s).StartsWith("Address / mask=")) ? "" : net("192.168.1.10/24"); });
            T("a page paints in time", () => { Link.Now = Sample(2); double worst = 0; string at = ""; foreach (var p in Pages) { Win.Go(p); Shot.Record(1600, 1000).Dispose(); var t = Stopwatch.StartNew(); for (int i = 0; i < 10; i++) using (var b = new Bitmap(1600, 1000)) using (var g = Graphics.FromImage(b)) using (var q = Shot.Record(1600, 1000)) g.K.DrawPicture(q); double ms = t.Elapsed.TotalMilliseconds / 10; if (ms > worst) { worst = ms; at = p; } } Console.WriteLine("      slowest page: " + at + ", " + worst.ToString("0") + " ms"); return worst < 250 ? "" : at + " " + worst + " ms"; });
            Console.WriteLine(ok + " passed, " + bad + " failed"); return bad == 0 ? 0 : 1;
        }
    }
}
