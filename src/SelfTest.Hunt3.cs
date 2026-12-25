// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Hunt3 (Terminal): flags joined with a number or a letter (sort -nk2, grep -2, du -hd1, base64 -w0, seq -s, shuf -n,
    // mkdir -pv, tee -a), a pasted path with spaces in cd and ls, and the status line's repaint.
    static partial class SelfTest
    {
        static void RefusedLast(string what, List<string[]> r, List<string> bad, Func<List<string[]>, string> all) { if (r.Count == 0 || r[r.Count - 1][0] != "2") bad.Add(what + " should be refused: " + all(r)); }
        static partial void Hunt3Tests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("shell: a pasted Windows path with spaces keeps every backslash (Hunt3)", () =>
            {
                var w = FullView.LexWords("cd C:\\Program Files\\Common Files"); if (string.Join("|", w) != "cd|C:/Program|Files/Common|Files") throw new InvalidOperationException(string.Join(" | ", w));
                w = FullView.LexWords("echo a\\b \\$x"); if (w.Count != 3 || w[1] != "ab") throw new InvalidOperationException("ordinary escapes changed: " + string.Join(" | ", w));
                w = FullView.LexWords("echo x; echo C:\\a b\\c"); if (w[w.Count - 1] != "b/c") throw new InvalidOperationException("path word after ; : " + string.Join(" | ", w));
            });
            T("shell: flags joined with numbers and letters read as GNU does (Hunt3)", () =>
            {
                var bad = new List<string>();
                var fv = new FullView(null, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                string h3n = "selftest-h3-" + Guid.NewGuid().ToString("N").Substring(0, 8), dir = Path.Combine(Program.DataDir, h3n);   /* 19 Dec (T21-1): a name nobody else uses - the finally deletes it */
                try
                {
                    fv.TestShellReset();
                    Action<string, string> chk = (cmd, want) => { int ex; string o = fv.TestShell(cmd, out ex).Trim(); if (o != want) bad.Add(cmd + " -> \"" + o.Replace("\n", "\\n") + "\" (exit " + ex + ")"); };
                    chk("printf 'x 3\\ny 1\\nz 2\\n' | sort -nk2 | head -1", "y 1");
                    chk("printf 'x 3\\ny 1\\nz 2\\n' | sort -rnk 2 | head -1", "x 3");
                    chk("printf 'a\\nb\\nX\\nc\\nd\\n' | grep -1 X", "b\nX\nc");
                    chk("printf 'a\\nb\\nX\\nc\\nd\\n' | grep -n1 X | head -1", "2-b");
                    chk("printf 'a\\nb\\nc\\n' | grep -e a -e c", "a\nc");
                    chk("echo abc | grep -o 'x*' | wc -l", "0");
                    chk("seq -s, 1 3", "1,2,3");
                    chk("seq -s ' ' 3", "1 2 3");
                    chk("echo hi | base64 -w0", "aGkK");
                    chk("printf 'a\\n' | shuf -n 1", "a");
                    chk("printf 'a\\nb\\nc\\n' | shuf -n 2 | wc -l", "2");
                    Directory.CreateDirectory(Path.Combine(dir, "My Folder")); File.WriteAllText(Path.Combine(dir, "My Folder", "x.txt"), "x");
                    chk("mkdir -pv /data/" + h3n + "/m; mkdir -pv /data/" + h3n + "/m; echo $?", "0");
                    chk("cd /data/" + h3n + "; echo a | tee -ai t.txt > /dev/null; echo b | tee -a t.txt > /dev/null; cat t.txt", "a\nb");
                    chk("ls -1 /data/" + h3n + "/My Folder", "x.txt");
                    chk("cd /data/" + h3n + "/My Folder && ls", "x.txt");
                    { int ex; string o = fv.TestShell("du -hd 1 /data/" + h3n + "", out ex); if (ex != 0 || o.IndexOf("no such", StringComparison.OrdinalIgnoreCase) >= 0) bad.Add("du -hd 1: exit " + ex + " " + o.Replace("\n", "\\n")); }
                    { int ex; fv.TestShell("du -d99999999999 /data/" + h3n + "", out ex); }   /* an overflow crashed it */
                }
                finally { fv.TestShellReset(); fv.Close(); fv.Dispose(); Application.DoEvents(); try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("QA 21 Dec round 3: calculators - SLA, UPS, video, cellular, Wi-Fi, jitter units and bad input", () =>
            {
                var bad = new List<string>(); var nf = System.Globalization.NumberFormatInfo.CurrentInfo;
                Func<List<string[]>, string> all = r => string.Join(" | ", r.Select(x => string.Join(" ; ", x)).ToArray());
                Func<List<string[]>, string, string> row = (r, name) => { var x = r.FirstOrDefault(y => y[1] == name); return x == null ? "(no " + name + " row)" : x[2]; };
                Action<string, List<string[]>> refused = (what, r) => { if (r.Count == 0 || r[0][0] != "2") bad.Add(what + " should be refused: " + all(r)); };
                /* BUG-41: 0 is 0% uptime, the same as 0% */
                if (!Calc.Sla("0")[0][2].StartsWith("0%", StringComparison.Ordinal) || Calc.Sla("0")[0][2] != Calc.Sla("0%")[0][2]) bad.Add("SLA 0: " + all(Calc.Sla("0")));
                /* BUG-42: long unit words, and the period is the word after "a" */
                if (row(Calc.Sla("1 day a year"), "Down a year") != "24 h" || row(Calc.Sla("1 d a year"), "Down a year") != "24 h") bad.Add("SLA 1 day a year: " + all(Calc.Sla("1 day a year")));
                if (row(Calc.Sla("1 week a year"), "Down a year") != "7 days" || row(Calc.Sla("2 hours a month"), "Down a month") != "2 h" || row(Calc.Sla("1 minute per day"), "Down a day") != "60 s") bad.Add("SLA long units: " + all(Calc.Sla("1 week a year")));
                refused("SLA 2 days a day", Calc.Sla("2 days a day"));
                /* BUG-43: multipliers apply to Wh */
                foreach (var b in new[] { "2x 120Wh", "2 x 120 Wh", "120 Wh x2", "120Wh \u00d72" }) if (!row(Calc.Ups(b, "100 W", ""), "On paper").Contains("from 240 Wh")) bad.Add("UPS " + b + ": " + all(Calc.Ups(b, "100 W", "")));
                if (!row(Calc.Ups("2 x 12 V 9 Ah", "300 W", ""), "On paper").Contains("from 216 Wh")) bad.Add("UPS 2 x 12 V 9 Ah changed");
                /* BUG-44/45: negative and malformed numbers refused */
                refused("UPS -12V -4Ah", Calc.Ups("-12V -4Ah", "100 W", "")); refused("UPS -216 Wh", Calc.Ups("-216 Wh", "100 W", "")); refused("UPS 1..2 Wh", Calc.Ups("1..2 Wh", "100 W", ""));
                refused("UPS load -300 W", Calc.Ups("216 Wh", "-300 W", "")); refused("UPS efficiency 1..2", Calc.Ups("216 Wh", "100 W", "1..2"));
                /* BUG-46: 1,0 = 1.0 = 1 = 100% (a fraction); 85 a percent; both said */
                string e1 = row(Calc.Ups("216 Wh", "216 W", "1,0"), "On paper");
                if (!e1.Contains("100%") || !e1.Contains("fraction") || Calc.Ups("216 Wh", "216 W", "1.0")[1][2].Replace("1.0", "1,0") != e1 || !row(Calc.Ups("216 Wh", "216 W", "1"), "On paper").Contains("100%")) bad.Add("UPS efficiency 1,0 / 1.0 / 1: " + e1);
                if (!row(Calc.Ups("216 Wh", "216 W", "85"), "On paper").Contains("85% efficiency (85 read as a percent)") || !row(Calc.Ups("216 Wh", "216 W", "0,85"), "On paper").Contains("fraction")) bad.Add("UPS efficiency 85 / 0,85: " + row(Calc.Ups("216 Wh", "216 W", "85"), "On paper"));
                /* BUG-47: one table of resolutions */
                foreach (var grp in new[] { new[] { "2160p", "4K", "UHD", "Ultra HD" }, new[] { "1440p", "2K", "QHD" }, new[] { "1080p", "FHD", "Full HD" }, new[] { "720p", "HD" }, new[] { "480p", "SD" } })
                {
                    string first = Calc.DataUse("1h " + grp[0], "", "")[0][2];
                    foreach (var a in grp) if (Calc.DataUse("1h " + a, "", "")[0][2] != first) bad.Add("data use 1h " + a + " = " + Calc.DataUse("1h " + a, "", "")[0][2] + ", 1h " + grp[0] + " = " + first);
                }
                if (Calc.DataUse("1h 2160p", "", "")[0][2] != "213 GB") bad.Add("data use 1h 2160p: " + Calc.DataUse("1h 2160p", "", "")[0][2]);
                refused("data use 1h 360p", Calc.DataUse("1h 360p", "", ""));
                /* BUG-48: unsupported MIMO refused, with the supported set */
                var c16 = Calc.Cellular("NR", "100 MHz", "16x16 64QAM", "30"); refused("cellular 16x16", c16); if (!all(c16).Contains("1 to 8")) bad.Add("cellular 16x16 doesn't say what's supported: " + all(c16));
                if (!Calc.Cellular("LTE", "20 MHz", "2x2 64QAM", "")[0][2].StartsWith("151 ", StringComparison.Ordinal)) bad.Add("cellular LTE 2x2 64QAM changed");
                /* BUG-49: only real Wi-Fi generations */
                refused("Wi-Fi 6.9", Calc.WifiRate("6.9", "80", "2")); refused("Wi-Fi 3", Calc.WifiRate("3", "80", "2"));
                foreach (var g in new[] { "6", "6E", "Wi-Fi 6", "wifi6e", "802.11ax", "ax" }) if (Calc.WifiRate(g, "80", "2")[0][2] != "1201 Mbps") bad.Add("Wi-Fi " + g + ": " + Calc.WifiRate(g, "80", "2")[0][2]);
                if (Calc.WifiRate("802.11n", "40", "2")[0][0] != "0" || Calc.WifiRate("be", "320", "1")[0][2] != "2882 Mbps") bad.Add("Wi-Fi 802.11n / be");
                /* BUG-50: packet time units; a plain number is ms, and the result says so */
                string j20 = Calc.JitterBuf("20-70 ms", "20", "")[0][2];
                foreach (var p in new[] { "0.02 s", "20 ms", "20ms", "0,02 s" }) if (Calc.JitterBuf("20-70 ms", p, "")[0][2] != j20) bad.Add("jitter packet time " + p + ": " + Calc.JitterBuf("20-70 ms", p, "")[0][2] + " vs " + j20);
                if (!row(Calc.JitterBuf("20-70 ms", "20", ""), "Packet time").Contains("plain number is ms") || !row(Calc.JitterBuf("20-70 ms", "0.02 s", ""), "Packet time").StartsWith("20 ms", StringComparison.Ordinal)) bad.Add("jitter packet time row");
                refused("jitter packet time 20 parsecs", Calc.JitterBuf("20-70 ms", "20 parsecs", ""));
                /* never NaN or Infinity in any row */
                foreach (var junk in new[] { "1..2", "-1", "0", "1e400", "999999999999999999999999999999", "1,2,3", "NaN", "x2", "\u221e" })
                    foreach (var r in new[] { Calc.Sla(junk), Calc.Ups(junk + " Wh", junk + " W", junk), Calc.Ups("216 Wh", "300 W", junk), Calc.DataUse(junk + " h " + junk, junk, junk), Calc.Cellular("NR", junk, junk, junk), Calc.WifiRate(junk, junk, junk), Calc.JitterBuf(junk, junk, junk) })
                    { string s = all(r); if (s.Contains(nf.NaNSymbol) && !junk.Contains("NaN") || s.Contains(nf.PositiveInfinitySymbol) && junk != "\u221e" || s.Contains(nf.NegativeInfinitySymbol)) bad.Add("NaN/Infinity for \"" + junk + "\": " + s); }
                /* round 4 - BUG-92: one IP packet holds 65,535 bytes; BUG-93: only non-final fragments are multiples of 8 */
                var cc = System.Globalization.CultureInfo.CurrentCulture; Func<List<string[]>, string, bool> has = (r, s) => r.Any(x => x[2].Contains(s));
                var u70 = Calc.Stack("udp ipv4 ethernet", "", "70000"); RefusedLast("UDP 70000 over IPv4", u70, bad, all); if (!has(u70, 65507.ToString("N0", cc))) bad.Add("UDP 70000 doesn't state 65,507: " + all(u70));
                if (Calc.Stack("udp ipv4 ethernet", "", "65507").Any(x => x[0] == "2") || !Calc.Stack("udp ipv4 ethernet", "", "65508").Any(x => x[0] == "2")) bad.Add("UDP over IPv4 limit is 65,507");
                if (Calc.Stack("udp ipv6 ethernet", "", "65527").Any(x => x[0] == "2") || !Calc.Stack("udp ipv6 ethernet", "", "65528").Any(x => x[0] == "2")) bad.Add("UDP over IPv6 limit is 65,527");
                if (!has(Calc.Stack("udp ipv4 ethernet", "1501", "2953"), "into 2 fragments") || !has(Calc.Stack("udp ipv4 ethernet", "", "2952"), "into 2 fragments")) bad.Add("fragment count: last fragment needn't be a multiple of 8 - " + all(Calc.Stack("udp ipv4 ethernet", "1501", "2953")));
                /* BUG-94: exact 2^k */
                if (!Calc.V6Split("2001:db8::/32", "2147483649")[0][2].EndsWith("/64", StringComparison.Ordinal) || !Calc.V6Split("2001:db8::/32", "2147483648")[0][2].EndsWith("/63", StringComparison.Ordinal) || !Calc.V6Split("2001:db8::/48", "257")[0][2].EndsWith("/57", StringComparison.Ordinal)) bad.Add("v6 split count: " + Calc.V6Split("2001:db8::/32", "2147483649")[0][2]);
                /* BUG-95: power units */
                string lb1 = Calc.LinkBudget("1 kW", "0", "5 km at 5.8 GHz", "")[0][2];
                if (lb1 != Calc.LinkBudget("1000 W", "0", "5 km at 5.8 GHz", "")[0][2] || lb1 != Calc.LinkBudget("60 dBm", "0", "5 km at 5.8 GHz", "")[0][2] || lb1 != Calc.LinkBudget("30 dBW", "0", "5 km at 5.8 GHz", "")[0][2] || lb1 != Calc.LinkBudget("1000000 mW", "0", "5 km at 5.8 GHz", "")[0][2]) bad.Add("link budget units: 1 kW gave " + lb1);
                refused("link budget 1 kHz", Calc.LinkBudget("1 kHz", "0", "5 km at 5.8 GHz", "")); refused("link budget 1 MW", Calc.LinkBudget("1 MW", "0", "5 km at 5.8 GHz", ""));
                /* BUG-96: 80+80 */
                var w88 = Calc.WifiRate("5", "80+80", "2"); if (w88[0][2] != Calc.WifiRate("5", "160", "2")[0][2] || !has(w88, "80+80")) bad.Add("Wi-Fi 80+80: " + all(w88));
                refused("Wi-Fi 80+40", Calc.WifiRate("6", "80+40", "2")); refused("Wi-Fi 7 80+80", Calc.WifiRate("7", "80+80", "2"));
                /* BUG-97: kbps plans */
                if (!has(Calc.Plan("500 kbps", "", "1 browse"), "of your 500 kbps")) bad.Add("plan 500 kbps: " + all(Calc.Plan("500 kbps", "", "1 browse")));
                /* BUG-98: fractional bits read the same both ways */
                string half = (0.5).ToString("0.##", cc); if (row(Calc.Units("0.5 bit"), "Bits") != half + " b · " + half + " bits") bad.Add("units 0.5 bit: " + row(Calc.Units("0.5 bit"), "Bits"));
                /* BUG-99: growth periods; TB stays bytes */
                if (row(Calc.Growth("10 TB", "10% per hour", ""), "In 12 months") == row(Calc.Growth("10 TB", "10% a month", ""), "In 12 months")) bad.Add("growth per hour read as per month");
                if (row(Calc.Growth("10 TB", "2 TB a year", ""), "In 12 months") != "12 TB" || row(Calc.Growth("10 TB", "1 TB per quarter", ""), "In 12 months") != "14 TB") bad.Add("growth 2 TB a year: " + row(Calc.Growth("10 TB", "2 TB a year", ""), "In 12 months"));
                refused("growth per fortnight", Calc.Growth("10 TB", "3% per fortnight", ""));
                /* BUG-100: exactly 100 years */
                if (!row(Calc.Growth("1 TB", "1 TB a month", "1201 TB"), "Full in").StartsWith("100 years", StringComparison.Ordinal) || row(Calc.Growth("1 TB", "1 TB a month", "1202 TB"), "Full in") != "over 100 years") bad.Add("growth 100 years: " + row(Calc.Growth("1 TB", "1 TB a month", "1201 TB"), "Full in"));
                /* the strict parser everywhere: "1..2" is refused, never read as 1 or a default */
                refused("cellular scs 1..2", Calc.Cellular("NR", "100 MHz", "4x4", "1..2")); refused("Wi-Fi width 1..2", Calc.WifiRate("6", "1..2", "2")); refused("Wi-Fi streams 1..2", Calc.WifiRate("6", "80", "1..2"));
                refused("TDM 1..2", Calc.Tdm("E1", "1..2")); refused("backup 1..2%", Calc.Backup("2 TB", "1 Gbps", "1..2%")); refused("link budget sens 1..2", Calc.LinkBudget("20 dBm", "0", "5 km at 5.8 GHz", "1..2"));
                refused("jitter 1..2", Calc.JitterBuf("1..2 ms", "20", "")); refused("RAID 1..2 disks", Calc.Raid("6", "1..2", "4 TB")); refused("SLA 1..2%", Calc.Sla("1..2%")); refused("growth 1..2%", Calc.Growth("10 TB", "1..2% a month", ""));
                if (row(Calc.Units("2 weeks"), "Time") != "14 days" || row(Calc.Sla("1 year a year"), "Uptime").StartsWith("0%", StringComparison.Ordinal) == false) bad.Add("Time: weeks and years");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("terminal: the status line updates where it is, on a screen that isn't full (Hunt3)", () =>
            {
                using (var f = new System.Drawing.Font(System.Drawing.FontFamily.GenericMonospace, 10f))
                using (var tv = new TermView(f) { Width = 600, Height = 400 })
                {
                    tv.Write("one\ntwo\n", System.Drawing.Color.White);
                    tv.Status(new List<TermView.Seg> { new TermView.Seg("running 1 s", System.Drawing.Color.White) });
                    tv.Status(new List<TermView.Seg> { new TermView.Seg("running 2 s", System.Drawing.Color.White) });
                    using (var bmp = new System.Drawing.Bitmap(600, 400)) tv.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, 600, 400));
                    string all = tv.ShownText(); if (all.IndexOf("running 2 s", StringComparison.Ordinal) < 0 || all.IndexOf("running 1 s", StringComparison.Ordinal) >= 0 || tv.AllText().IndexOf("running", StringComparison.Ordinal) >= 0 /* T81-4: not in the copied log */) throw new InvalidOperationException("status line: " + all.Replace("\n", "\\n"));
                }
            });
            T("QA 21 Dec round 5: passport - traffic sum, name prefixes, change flags, merged sessions, 7-day clip, unknown states, start-up dedupe and first seen", () =>
            {
                var bad = new List<string>(); var now = DateTime.Now; string capsWas = Cfg.AppCaps;
                Func<string, DateTime, double, string, string, string[]> ses = (prog, from, min, ver, gpu) => { var c = new string[24]; for (int i = 0; i < 24; i++) c[i] = ""; c[0] = from.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture); c[1] = from.AddMinutes(min).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture); c[2] = prog; c[4] = ver; c[5] = min.ToString(CultureInfo.InvariantCulture); c[20] = gpu; return c; };
                var app = new Storage.App { Name = "Widget", Install = @"C:\Apps\Widget" }; var exes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Widget.exe", "helper.exe" }; string main = @"C:\Apps\Widget\Widget.exe";
                var none = new List<string[]>(); var noCam = new List<SecWatch.Sess>(); var noEv = new List<Ledger.E>();
                Func<List<string[]>, AppBytes.View, List<SecWatch.Sess>, List<Conn>, List<Ledger.E>, AppPassport.P> make = (s, v, c, n, e) => AppPassport.Make(app, exes, main, s, v, c, n, e);
                try
                {
                    Cfg.AppCaps = "";
                    /* QA-037, 038: every row of its programs, in any order, and never Widget Pro's */
                    foreach (var turn in new[] { false, true })
                    {
                        var rows = new List<AppBytes.Row> { new AppBytes.Row { Name = "Widget", Down = 100, Up = 1 }, new AppBytes.Row { Name = "helper", Down = 200, Up = 2 }, new AppBytes.Row { Name = "Widget Pro", Down = 5000 } }; if (turn) rows.Reverse();
                        var v = new AppBytes.View { State = AppBytes.State.Ready }; v.Days[2].AddRange(rows); var p = make(none, v, noCam, null, noEv); if (p.Down != 300 || p.Up != 3 || !p.DataRead) bad.Add("traffic " + p.Down + "/" + p.Up + (turn ? " reversed" : ""));
                    }
                    var ff = new AppPassport.P { App = new Storage.App { Name = "Mozilla Firefox (x64 en-US)" } }; if (!AppPassport.Mine(ff, "Mozilla Firefox")) bad.Add("a version in the name isn't another app"); if (AppPassport.Mine(new AppPassport.P { App = app }, "Widget Pro") || AppPassport.Mine(new AppPassport.P { App = new Storage.App { Name = "Widget Pro" } }, "Widget")) bad.Add("Widget and Widget Pro taken for one app");
                    /* QA-039, 040, 041 */
                    Func<string, Ledger.E> sec = t => new Ledger.E { T = now.AddDays(-2), Kind = "Security", Lv = 2, Text = t };
                    if (make(none, null, noCam, null, new List<Ledger.E> { sec("WidgetsPro.exe's publisher changed - was A") }).PublisherChanged || make(none, null, noCam, null, new List<Ledger.E> { sec("Widget Pro's publisher changed") }).PublisherChanged) bad.Add("another app's publisher change flagged");
                    var many = new List<Ledger.E> { sec("Widget.exe's Publisher changed - was A") }; for (int i = 0; i < 12; i++) many.Add(new Ledger.E { T = now.AddHours(-i), Kind = "change", Text = "Widget updated: " + i });
                    var pm = make(none, null, noCam, null, many); if (!pm.PublisherChanged || pm.History.Count != 10) bad.Add("a publisher change was lost behind ten newer lines");
                    if (!make(none, null, noCam, null, new List<Ledger.E> { sec("helper.exe is no longer signed - It was signed by A") }).PublisherChanged) bad.Add("a lost signature isn't flagged");
                    if (AppPassport.Names("WidgetsPro went online", "Widget") || AppPassport.Names("Widget Pro went online", "Widget") || !AppPassport.Names("New start-up item: Widget", "Widget") || !AppPassport.Names("widget.exe is waiting for connections on port 80", "Widget")) bad.Add("whole names in History");
                    /* QA-042, 043, 054: side by side counts once, versions of the main program only, and only 30 days */
                    var d3 = now.AddDays(-3);
                    var ps = make(new List<string[]> { ses("helper", d3, 60, "2", ""), ses("Widget", d3, 60, "1", "0"), ses("Widget", d3.AddMinutes(30), 60, "1", ""), ses("Widget", now.AddDays(-45), 600, "0.9", "") }, null, noCam, null, noEv);
                    if (Math.Abs(ps.Hours - 1.5) > 0.02 || ps.Sessions != 3) bad.Add("merged hours " + ps.Hours + ", sessions " + ps.Sessions); if (string.Join(",", ps.Versions) != "1") bad.Add("versions " + string.Join(",", ps.Versions));
                    var old = make(new List<string[]> { ses("Widget", now.AddDays(-45), 600, "1", "") }, null, noCam, null, noEv); if (old.Hours != 0 || old.Sessions != 0 || old.LastUsed < now.AddDays(-46)) bad.Add("a session 45 days ago counted in 30 days");
                    /* QA-044, 048 */
                    var ls = Enumerable.Range(3001, 11).Select(i => new Conn { Proc = "Widget", State = "LISTEN", Local = "0.0.0.0:" + i, LocalPort = i }).ToList(); if (make(none, null, noCam, ls, noEv).Ports.Count != 11) bad.Add("not every port");
                    /* QA-045, 046 */
                    var pc = make(none, null, new List<SecWatch.Sess> { new SecWatch.Sess { Sense = "webcam", App = "Widget", Start = now.AddDays(-9), Stop = now.AddDays(-5) }, new SecWatch.Sess { Sense = "webcam", App = "Widget", Start = now.AddDays(-9), Stop = now.AddDays(-8) }, new SecWatch.Sess { Sense = "location", App = "Widget", Start = now.AddHours(-2), Stop = now } }, null, noEv);
                    if (pc.Cam != 1 || Math.Abs(pc.CamMin - 2880) > 2 || pc.Mic != 0) bad.Add("7-day edge: " + pc.Cam + " uses, " + pc.CamMin + " min, mic " + pc.Mic);
                    /* QA-047, 048, 072, 098: not known is null, and known zero stays zero */
                    var pn = make(none, null, noCam, null, noEv); var js = AppPassport.Json(pn); var nt = (Dictionary<string, object>)js["network"]; var dk = (Dictionary<string, object>)js["disk"]; var pv = (Dictionary<string, object>)js["privacy_7_days"];
                    if (nt["ports_open_to_network"] != null || !false.Equals(nt["connections_read"]) || dk["install_bytes"] != null || (string)dk["install_from"] != "not known" || pv["starts_with_windows"] != null || !false.Equals(pv["startup_read"]) || !double.IsNaN(pn.GpuMax)) bad.Add("unknown told as known: " + Json.Write(js));
                    pn = make(none, null, noCam, new List<Conn>(), noEv); pn.Startup = false; js = AppPassport.Json(pn); nt = (Dictionary<string, object>)js["network"]; pv = (Dictionary<string, object>)js["privacy_7_days"];
                    if (!(nt["ports_open_to_network"] is List<object>) || !true.Equals(nt["connections_read"]) || !false.Equals(pv["starts_with_windows"]) || ps.GpuMax != 0) bad.Add("known told as unknown: " + Json.Write(js));
                }
                finally { Cfg.AppCaps = capsWas; }
                /* QA-055, 056: 90 days, watched without a hole of over a week */
                Func<int, int, List<string[]>> daily = (a, b) => Enumerable.Range(b, a - b + 1).Select(i => ses("x", now.AddDays(-i), 60, "", "")).ToList();
                if (!FullView.AppsIdleKnown(AppPassport.WatchedSince(daily(92, 0), now), now) || FullView.AppsIdleKnown(AppPassport.WatchedSince(daily(88, 0), now), now)) bad.Add("90 days of watching");
                var hole = daily(95, 60); hole.AddRange(daily(20, 0)); double hd = (now - AppPassport.WatchedSince(hole, now)).TotalDays; if (hd > 21 || hd < 19) bad.Add("a 40-day hole is watching: " + hd); if (AppPassport.WatchedSince(new List<string[]>(), now) != now) bad.Add("nothing watched");
                /* QA-062: the same app, read again */
                if (!AppPassport.Same(app, new Storage.App { Name = "Widget", Install = @"C:\Apps\Widget" }) || AppPassport.Same(app, null)) bad.Add("same app");
                /* QA-096: the program with the app's name, not the biggest */
                Func<string, string[], string> pick = (n, f) => AppPassport.PickMain(f.Select((z, i) => new KeyValuePair<string, long>(@"C:\Apps\W\" + z, 1000L * (i + 1))).ToList(), n);
                if (pick("Widget", new[] { "Widget.exe", "tool.exe", "WidgetUpdater.exe" }) != @"C:\Apps\W\Widget.exe" || pick("Widget", new[] { "one.exe", "two.exe" }) != "" || pick("Widget", new[] { "main.exe", "Update.exe" }) != @"C:\Apps\W\main.exe") bad.Add("main program");
                /* QA-097, 069: by the full path */
                var pw = new AppPassport.P { App = app, Exes = exes, Main = main }; exes.Add("Update.exe");
                Func<string, Startup.Item> run = cmd => new Startup.Item { Name = "n", Bucket = "Run", Command = cmd, Exe = Startup.ExeOf(cmd) };
                if (AppPassport.StartsIt(pw, run("\"C:\\Apps\\Other\\Update.exe\" --start")) || !AppPassport.StartsIt(pw, run("\"C:\\Apps\\Widget\\Update.exe\" --start")) || !AppPassport.StartsIt(pw, run("Widget.exe"))) bad.Add("starts with Windows by path");
                var other = new Storage.App { Name = "Other", Install = @"C:\Apps\Other", Exe = @"C:\Apps\Other\Update.exe" }; var two = new List<Storage.App> { other, app };
                if (AppPassport.FindAt(two, "Update", @"C:\Apps\Widget\Update.exe") != app || AppPassport.FindAt(two, "Update", @"C:\Apps\Third\Update.exe") != null || AppPassport.FindAt(two, "Widget", "") != app) bad.Add("passport by path");
                /* QA-064 to 067 */
                var its = Enumerable.Range(0, 90).Select(i => run(@"C:\Apps\Same\same.exe -n " + i)).ToList(); its.Add(run(@"C:\Apps\Last\last.exe")); var progs = FullView.StartupPrograms(its); if (progs.Count != 2 || !progs[1].EndsWith("last.exe", StringComparison.Ordinal)) bad.Add("start-up programs: " + progs.Count);
                string sg = null; if (FullView.StartupDot(its[0], false, ref sg) != 3) bad.Add("not looked at is green"); sg = "?"; if (FullView.StartupDot(its[0], false, ref sg) != 1 || sg != "?") bad.Add("a missing file is green");
                sg = "?"; if (FullView.StartupDot(run("rundll32 x.dll"), false, ref sg) != 3 || sg != null) bad.Add("rundll32 called missing"); sg = "Acme"; if (FullView.StartupDot(its[0], false, ref sg) != 0) bad.Add("a signed one isn't green");
                var from0 = now.AddDays(-60); if (FullView.StartupAge(from0, from0, now) != 1 || FullView.StartupAge(now.AddDays(-5), from0, now) != 2 || FullView.StartupAge(now.AddDays(-40), from0, now) != 3 || FullView.StartupAge(DateTime.MinValue, from0, now) != 0) bad.Add("start-up age");
                var u1 = new Startup.Item { Name = "Tray", Bucket = "Run", User = true }; var u2 = new Startup.Item { Name = "Tray", Bucket = "Run32" }; Func<string, DateTime> byName = key => key == "start|Tray" ? from0 : DateTime.MinValue;
                if (FullView.StartupSeen(u1, new List<Startup.Item> { u1, u2 }, byName) != DateTime.MinValue || FullView.StartupSeen(u1, new List<Startup.Item> { u1 }, byName) != from0) bad.Add("two entries of one name share a first-seen date");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
