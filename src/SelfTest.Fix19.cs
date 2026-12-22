// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // 19 Dec: the confirmed bugs fixed before 1.1.9 - one check per cause, so none comes back another way.
    static partial class SelfTest
    {
        static partial void Fix19Tests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("fix19: a time kept ahead of now is as old as can be, never fresh for ever", () =>
            {
                var bad = new List<string>();
                if (Clock.Age(DateTime.Now.AddDays(3)) != TimeSpan.MaxValue) bad.Add("3 days ahead read as fresh");
                if (Clock.AgeUtc(DateTime.UtcNow.AddHours(2)) != TimeSpan.MaxValue) bad.Add("2 h ahead (UTC) read as fresh");
                if (Clock.Age(DateTime.Now.AddMinutes(2)) != TimeSpan.Zero) bad.Add("2 min ahead (clock wobble) isn't now");
                if (Math.Abs(Clock.Age(DateTime.Now.AddHours(-5)).TotalHours - 5) > 0.01) bad.Add("5 h ago");
                if (FullView.CvCurrent(DateTime.Today.AddDays(9), DateTime.Today)) bad.Add("a rate dated next week is current");
                var hours = Enumerable.Range(0, 72).Select(h => new Weather.Hour { Utc = DateTime.UtcNow.Date.AddHours(h), Code = 1, Temp = 5 }).ToList();
                if (!Weather.NeedFetch(hours, DateTime.UtcNow.AddDays(2), DateTime.UtcNow, "hourly")) bad.Add("a forecast kept from the future isn't fetched again");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("fix19: numbers - 1e3, jitter across a lost reply, Wi-Fi 7 only for 802.11be", () =>
            {
                var bad = new List<string>();
                if (Calc.P("1e3") != 1000 || Calc.P("2.5E-2") != 0.025) bad.Add("1e3 = " + Calc.P("1e3"));
                double j = GameStat.Jitter(new[] { 10.0, 50, double.NaN, 12, 14 });
                if (Math.Abs(j - (40 + 2) / 2.0) > 0.01) bad.Add("jitter paired replies a loss apart: " + j);
                if (!double.IsNaN(GameStat.Jitter(new[] { 10.0, double.NaN, 20 }))) bad.Add("no neighbours, yet a jitter");
                if (LinkInfo.Gen("Killer Wi-Fi 6E AX1675 beamforming 802.11ax") != "Wi-Fi 6 / 6E") bad.Add("beamforming read as Wi-Fi 7");
                if (LinkInfo.Gen("802.11be") != "Wi-Fi 7" || LinkInfo.Gen("802.11ac") != "Wi-Fi 5" || LinkInfo.Gen("802.11n") != "Wi-Fi 4") bad.Add("the plain names");
                if (Evidence.Label("h") != "measured") bad.Add("history rows have no pill");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("fix19: Terminal - dirname /, POSIX classes, C's %e and %g", () =>
            {
                var bad = new List<string>();
                foreach (var c in new[] { new[] { "/", "/" }, new[] { "/a", "/" }, new[] { "a/b/", "a" }, new[] { "a", "." }, new[] { "/a/b", "/a" }, new[] { "//", "/" } })
                    if (FullView.DirName(c[0]) != c[1]) bad.Add("dirname " + c[0] + " = " + FullView.DirName(c[0]));
                if (!Regex.IsMatch("ab12", FullView.Posix("^[[:alpha:]]+[[:digit:]]+$")) || Regex.IsMatch("d", FullView.Posix("^[[:digit:]]$"))) bad.Add("[[:digit:]] isn't a digit");
                foreach (var c in new[] { Tuple.Create(1.5, 'e', "1.500000e+00"), Tuple.Create(999999.5, 'g', "1e+06"), Tuple.Create(0.0001, 'g', "0.0001"), Tuple.Create(123456.0, 'g', "123456"), Tuple.Create(0.5, 'g', "0.5") })
                    if (ShellAwk.CFloat(c.Item1, c.Item2, -1) != c.Item3) bad.Add("%" + c.Item2 + " " + c.Item1 + " = " + ShellAwk.CFloat(c.Item1, c.Item2, -1));
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("fix19: Ask reads plurals, hyphens and contractions as the words they are", () =>
            {
                var bad = new List<string>();
                if (Ask.Stem("games") != Ask.Stem("game")) bad.Add("games/game: " + Ask.Stem("games") + "/" + Ask.Stem("game"));
                if (Ask.Stem("boxes") != "box") bad.Add("boxes: " + Ask.Stem("boxes"));
                var a = Ask.Understand("why does my wi-fi keep dropping"); var b = Ask.Understand("why does my wifi keep dropping");
                if (a.Intent != b.Intent) bad.Add("wi-fi " + a.Intent + " vs wifi " + b.Intent);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("PC care: one temp walk serves the temp card and Quick tidy; Check again and clean-up count fresh", () =>
            {
                /* 19 Dec perf (PC test): the check walked the temp folders twice - 62% of its processor time */
                var bad = new List<string>(); string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-scan-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                string t0 = Environment.GetEnvironmentVariable("TMP"), e0 = Environment.GetEnvironmentVariable("TEMP");
                try
                {
                    System.IO.Directory.CreateDirectory(tmp); string f = System.IO.Path.Combine(tmp, "old.txt"); System.IO.File.WriteAllText(f, "x"); System.IO.File.SetLastWriteTime(f, DateTime.Now.AddDays(-10)); System.IO.File.SetLastAccessTime(f, DateTime.Now.AddDays(-10));
                    Environment.SetEnvironmentVariable("TMP", tmp); Environment.SetEnvironmentVariable("TEMP", tmp);
                    /* the lighter listing finds exactly what the old walk found: old files deep down, not new ones, never through a link */
                    string sub = System.IO.Path.Combine(tmp, "sub", "deeper"); System.IO.Directory.CreateDirectory(sub); string g = System.IO.Path.Combine(sub, "old2.bin"); System.IO.File.WriteAllText(g, "yy"); System.IO.File.SetLastWriteTime(g, DateTime.Now.AddDays(-9)); System.IO.File.SetLastAccessTime(g, DateTime.Now.AddDays(-9));
                    System.IO.File.WriteAllText(System.IO.Path.Combine(tmp, "new.txt"), "n");
                    try { using (var pr = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c mklink /J \"" + System.IO.Path.Combine(tmp, "link") + "\" \"" + sub + "\"") { UseShellExecute = false, CreateNoWindow = true })) pr.WaitForExit(5000); } catch (System.ComponentModel.Win32Exception) { }
                    var cut = DateTime.UtcNow.AddDays(-7); var far = DateTime.UtcNow.AddSeconds(20);
                    string fast = string.Join("|", CareFix.OldTempFast(cut, far, null).Select(x => x.FullName.ToLowerInvariant()).OrderBy(x => x)), slow = string.Join("|", CareFix.OldTempSlow(cut, far, null).Select(x => x.FullName.ToLowerInvariant()).OrderBy(x => x));
                    if (fast != slow) bad.Add("the two walks differ: " + fast + " vs " + slow);
                    if (fast.Split('|').Length != 2) bad.Add("want the 2 old files, got: " + fast);
                    try { System.IO.Directory.Delete(System.IO.Path.Combine(tmp, "link")); } catch (System.IO.IOException) { }
                    var a = CareFix.ScanTemp(); var b = CareFix.ScanTemp();
                    if (!ReferenceEquals(a, b)) bad.Add("a second scan straight after walked again");
                    if (ReferenceEquals(a, CareFix.ScanTemp(TimeSpan.Zero))) bad.Add("a fresh scan reused the old one");
                    var a2 = CareFix.ScanTemp(); if (!ReferenceEquals(a2, CareFix.ScanTemp(TimeSpan.FromMinutes(30)))) bad.Add("opening PC care walked again instead of using the count it has");
                    var c = CareFix.ScanTemp(); CareFix.CleanTemp(c);
                    if (ReferenceEquals(c, CareFix.ScanTemp())) bad.Add("after a clean-up the old count was reused");
                    string tmp2 = tmp + "-b"; System.IO.Directory.CreateDirectory(tmp2); Environment.SetEnvironmentVariable("TMP", tmp2); Environment.SetEnvironmentVariable("TEMP", tmp2);
                    var d = CareFix.ScanTemp(); Environment.SetEnvironmentVariable("TMP", tmp); Environment.SetEnvironmentVariable("TEMP", tmp);
                    if (ReferenceEquals(d, CareFix.ScanTemp())) bad.Add("another temp folder was answered from the old count");
                    try { System.IO.Directory.Delete(tmp2, true); } catch (System.IO.IOException) { }
                }
                finally { Environment.SetEnvironmentVariable("TMP", t0); Environment.SetEnvironmentVariable("TEMP", e0); CareFix.ForgetScan(); try { System.IO.Directory.Delete(tmp, true); } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("lab profile tidy: everything goes but your diagrams; only the lab's own Edge is matched", () =>
            {
                /* 19 Dec PC test: 248 MB of Edge's downloaded parts stayed - now a keep list */
                var bad = new List<string>();
                string prof = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AdeeboMeter-test-prof-" + Guid.NewGuid().ToString("N"));
                try
                {
                    foreach (var d in new[] { @"Default\Local Storage\leveldb", @"Default\IndexedDB", @"Default\Session Storage", @"Default\Cache", @"Default\Network", "ProvenanceData", "Edge Wallet", "GrShaderCache" })
                        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(prof, d));
                    var rm = LabLink.Removable(prof).Select(x => x.Substring(prof.Length + 1)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                    string got = string.Join(", ", rm);
                    if (got != @"Default\Cache, Default\Network, Edge Wallet, GrShaderCache, ProvenanceData") bad.Add("removable: " + got);
                }
                finally { try { System.IO.Directory.Delete(prof, true); } catch (System.IO.IOException) { } }
                string p = @"C:\Users\x\AppData\Local\AdeeboMeter\lab\edge-profile";
                if (!LabLink.ProfileArg("msedge.exe --app=\"x\" --user-data-dir=\"" + p + "\" --no-first-run", p)) bad.Add("the lab's Edge not matched");
                if (LabLink.ProfileArg("msedge.exe --user-data-dir=\"" + p + "2\"", p) || LabLink.ProfileArg("msedge.exe --profile-directory=Default", p)) bad.Add("another Edge matched");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("fix19: Everything runs each tool once; a side file has a name nobody can guess", () =>
            {
                var bad = new List<string>();
                var all = Checkups.Find("all");
                if (all != null) foreach (var g in all.Steps.GroupBy(s => s.Kind + "|" + s.Id + "|" + string.Join("#", s.Inputs)).Where(g => g.Count() > 1)) bad.Add(g.Key + " x" + g.Count());
                string t1 = Program.TmpFor("x.txt"), t2 = Program.TmpFor("x.txt");
                if (t1 == t2 || !Regex.IsMatch(t1, @"^x\.txt\.[0-9a-f]{12}\.tmp$")) bad.Add("tmp names: " + t1 + " " + t2);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("fix19: what leaves the app is clean - secrets hidden, JSON and XML valid, no terminal escapes", () =>
            {
                var bad = new List<string>();
                foreach (var t in new[] { "{\"token\": 123456789}", "{\"api_key\": 98765}", "aws_secret_access_key=AKIAXYZ&x=1", "x-api-key: abc123", "password: hunter2", "Authorization: Bearer abcdefghijk" })
                { string h = Reach.HideSecrets(t); if (h.IndexOf("123456789", StringComparison.Ordinal) >= 0 || h.IndexOf("98765", StringComparison.Ordinal) >= 0 || h.IndexOf("AKIAXYZ", StringComparison.Ordinal) >= 0 || h.IndexOf("abc123", StringComparison.Ordinal) >= 0 || h.IndexOf("hunter2", StringComparison.Ordinal) >= 0 || h.IndexOf("abcdefghijk", StringComparison.Ordinal) >= 0) bad.Add("not hidden: " + h); }
                if (Reach.HideSecrets("design: blue, author: me") != "design: blue, author: me") bad.Add("an ordinary word hidden");
                if (Reach.HideSecrets("Authorization: Basic dXNlcjpwYXNz").Contains("dXNlcjpwYXNz")) bad.Add("Basic user:password left: " + Reach.HideSecrets("Authorization: Basic dXNlcjpwYXNz"));   /* 19 Dec PC review */
                if (Reach.HideSecrets("a basic test") != "a basic test") bad.Add("the word basic hidden");
                /* 19 Dec PC review: a root's own SHA-1 seal isn't a weakness (DigiCert Global Root CA is sha1RSA); a seal by an issuer is */
                /* (.NET Framework can't make a SHA-1 certificate to test with, so the rule and the self-signed test are checked apart) */
                if (CertTools.WeakSeal("sha1RSA", true) || !CertTools.WeakSeal("sha1RSA", false) || !CertTools.WeakSeal("md5RSA", false) || CertTools.WeakSeal("sha256RSA", false)) bad.Add("the SHA-1 seal rule");
                using (var rk = System.Security.Cryptography.RSA.Create(2048))
                {
                    var rq = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=Test Root", rk, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
                    using (var root = rq.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5)))
                    {
                        if (!CertTools.SelfSigned(root)) bad.Add("a self-signed root not seen as one");
                        var lq = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=leaf.example", rk, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
                        using (var leaf = lq.Create(root.SubjectName, System.Security.Cryptography.X509Certificates.X509SignatureGenerator.CreateForRSA(rk, System.Security.Cryptography.RSASignaturePadding.Pkcs1), DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1), new byte[] { 1, 2, 3 }))
                            if (CertTools.SelfSigned(leaf)) bad.Add("a leaf signed by an issuer seen as self-signed");
                    }
                }
                if (FullView.JqStr("a\u0001b\bc") != "\"a\\u0001b\\bc\"") bad.Add("jq: " + FullView.JqStr("a\u0001b\bc"));
                if (FullView.XmlOk("a\u0000b\u001Bc\td") != "abc\td") bad.Add("xml");
                if (FullView.ShPlain("\u001B[31mred\u001B[0m \u001B]0;title\u0007x\u0007") != "red x") bad.Add("escapes: " + FullView.ShPlain("\u001B[31mred\u001B[0m \u001B]0;title\u0007x\u0007"));
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("QA 21 Dec round 4: finance calculators - fees, signs, bad text, huge values, position size, aligned lists, strict numbers, tons, whole-word futures", () =>
            {
                var bad = new List<string>();
                Func<List<string[]>, string> all = rows => string.Join(" | ", rows.Select(r => r[1] + ": " + r[2]));
                Func<List<string[]>, bool> refused = rows => rows.Count == 1 && rows[0][0] == "2";
                Func<List<string[]>, string, string> val = (rows, name) => { var r = rows.FirstOrDefault(z => z[1] == name); return r == null ? "" : r[2]; };
                /* BUG-82: ".5%" is 0.5%, the same answer as "0.5%" */
                if (all(Calc.Pnl("100", "110", "100", ".5%")) != all(Calc.Pnl("100", "110", "100", "0.5%"))) bad.Add(".5% isn't 0.5%: " + all(Calc.Pnl("100", "110", "100", ".5%")));
                /* BUG-83: two percentages add up (0.5% + 0.25% = 0.75%) - never the second ignored */
                if (all(Calc.Pnl("100", "110", "100", "0.5% 0.25%")) != all(Calc.Pnl("100", "110", "100", "0.75%"))) bad.Add("two percentages: " + all(Calc.Pnl("100", "110", "100", "0.5% 0.25%")));
                if (all(Calc.Pnl("100", "110", "100", "9.99, 0.5 % fx")) != all(Calc.Pnl("100", "110", "100", "9.99 + 0.5%"))) bad.Add("the form's fee text");
                /* BUG-84: "- $5" is a negative fee - refused */
                foreach (var f in new[] { "- $5", "-$5", "$-5", "-5", "0.5% -0.1%" }) if (!refused(Calc.Pnl("100", "110", "100", f))) bad.Add("negative fee taken: " + f);
                /* BUG-85: fee text that doesn't read is refused, never zero fees */
                foreach (var f in new[] { "abc", "five dollars", "1.2.3", "5 bananas", "9.99, 1, 2" }) if (!refused(Calc.Pnl("100", "110", "100", f))) bad.Add("junk fee taken: " + f);
                if (!refused(Calc.Pnl("100", "110", "100", "60% 50%"))) bad.Add("percentages over 100% taken");
                /* BUG-86: huge inputs or results - a refusal, never NaN/Infinity */
                foreach (var rows in new[] { Calc.Pnl("1e300", "1e300", "1e300", ""), Calc.Pnl("999999999999", "999999999999", "999999999999", ""), Calc.FuturesCalc("Gold", "999999999999", "999999999999", "99"), Calc.AvgCost("1e11, 1e11", "1e11, 1e11"), Calc.TickRate("1e-300", "40", "2"), Calc.CompoundCalc("1e400", "0", "5", "10") })
                { string s = all(rows); if (s.Contains("NaN") || s.Contains("Infinity") || s.Contains("∞") || !refused(rows)) bad.Add("huge: " + s); }
                /* BUG-87: 1000 at 1% (10) with 0.10 a share at risk is 100 shares, not 99 */
                if (!val(Calc.PosSize("1000", "1%", "1.10", "1.00"), "Shares").StartsWith("100 ", StringComparison.Ordinal)) bad.Add("position size: " + all(Calc.PosSize("1000", "1%", "1.10", "1.00")));
                if (!val(Calc.PosSize("20000", "1%", "50", "47"), "Shares").StartsWith("66 ", StringComparison.Ordinal)) bad.Add("position size 20000/1%/50/47");
                /* BUG-88: a bad entry in either list is named (never dropped), and the lists must be the same length */
                var ac = Calc.AvgCost("50, abc, 40", "10, 10, 20"); if (!refused(ac) || ac[0][2].IndexOf("entry 2", StringComparison.Ordinal) < 0) bad.Add("bad price entry: " + all(ac));
                ac = Calc.AvgCost("50, 45, 40", "10, x, 20"); if (!refused(ac) || ac[0][1] != "Shares" || ac[0][2].IndexOf("entry 2", StringComparison.Ordinal) < 0) bad.Add("bad share entry: " + all(ac));
                if (!refused(Calc.AvgCost("50, 45, 40", "10, 20"))) bad.Add("lists of different lengths taken");
                if (!val(Calc.AvgCost("50, 45, 40", "10, 10, 20"), "Average cost").StartsWith("$" + (43.75).ToString("N2", System.Globalization.CultureInfo.CurrentCulture), StringComparison.Ordinal)) bad.Add("avg cost: " + all(Calc.AvgCost("50, 45, 40", "10, 10, 20")));
                if (!val(Calc.AvgCost("1,000; 2,000", "1; 1"), "Average cost").StartsWith("$" + (1500.0).ToString("N0", System.Globalization.CultureInfo.CurrentCulture), StringComparison.Ordinal)) bad.Add("thousands in a list: " + all(Calc.AvgCost("1,000; 2,000", "1; 1")));
                /* BUG-89: strict numbers - "1.2.3" is refused, the usual ways of writing a number still read */
                if (!refused(Calc.CompoundCalc("1.2.3", "0", "5", "10"))) bad.Add("1.2.3 read: " + all(Calc.CompoundCalc("1.2.3", "0", "5", "10")));
                foreach (var c in new[] { new object[] { ".5", 0.5 }, new object[] { "1,5", 1.5 }, new object[] { "1,234.5", 1234.5 }, new object[] { "1.234,5", 1234.5 }, new object[] { "1 000,5", 1000.5 }, new object[] { "$12.40", 12.4 }, new object[] { "- $5", -5.0 }, new object[] { "1e3", 1000.0 }, new object[] { "75 a barrel", 75.0 }, new object[] { "2%", 2.0 } })
                { double v = Calc.MNum((string)c[0]); if (Math.Abs(v - (double)c[1]) > 1e-9) bad.Add((string)c[0] + " read as " + v); }
                foreach (var j in new[] { "1.2.3", "12abc", "50, 45", "--5", "1e400", "abc", "5 apples" }) if (!double.IsNaN(Calc.MNum(j))) bad.Add(j + " read as " + Calc.MNum(j));
                /* BUG-90: long ton 2240 lb (1016.0469 kg), short ton 2000 lb, tonne 1000 kg */
                if (val(Calc.ComConv("1", "long ton", ""), "kg") != (1016.0469).ToString("N0", System.Globalization.CultureInfo.CurrentCulture)) bad.Add("long ton: " + all(Calc.ComConv("1", "long ton", "")));
                if (val(Calc.ComConv("1", "long ton", ""), "lb") != (2240.0).ToString("N0", System.Globalization.CultureInfo.CurrentCulture)) bad.Add("long ton in lb: " + val(Calc.ComConv("1", "long ton", ""), "lb"));
                if (val(Calc.ComConv("1", "ton", ""), "lb") != (2000.0).ToString("N0", System.Globalization.CultureInfo.CurrentCulture)) bad.Add("short ton in lb: " + val(Calc.ComConv("1", "ton", ""), "lb"));
                if (val(Calc.ComConv("1", "metric tons", ""), "kg") != (1000.0).ToString("N0", System.Globalization.CultureInfo.CurrentCulture)) bad.Add("metric ton");
                /* BUG-91: whole words - "goldfish" isn't gold; the names and symbols still are */
                if (!refused(Calc.FuturesCalc("goldfish", "2000", "1", ""))) bad.Add("goldfish read as a contract");
                foreach (var c in new[] { "Gold", "gold", "GC", "natural gas", "crude", "WTI crude oil", "soybeans" }) if (refused(Calc.FuturesCalc(c, "50", "1", ""))) bad.Add("contract not found: " + c);
                if (val(Calc.FuturesCalc("natural gas", "3", "1", ""), "One contract controls").IndexOf("MMBtu", StringComparison.Ordinal) < 0) bad.Add("natural gas isn't natural gas");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
