// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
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
        }
    }
}
