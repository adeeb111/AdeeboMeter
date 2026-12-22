// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // Hunt2 (1 Dec): security and online checks - the new-version tag, the app versions that are flagged for sure, every
    // "Chromium ..." flaw reaching Chrome, the pause end time, Patch Tuesday across a year end, and the address checks that
    // keep a link or a redirect off this PC and the LAN. No network: names are IP literals.
    static partial class SelfTest
    {
        static partial void Hunt2Tests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("security: new version - only a strictly newer plain release, and a huge tag can't throw", () =>
            {
                var bad = new List<string>();
                if (NewVersion.TagOf("{\"url\":\"x\",\"tag_name\": \"v1.1.9\",\"prerelease\":false}") != "v1.1.9") bad.Add("tag not read");
                if (NewVersion.TagOf("{\"tag_name\":\"v1.2.0-rc1\"}") != "") bad.Add("a pre-release tag was taken");
                if (NewVersion.TagOf("<html>sign in</html>") != "") bad.Add("junk gave a tag");
                if (NewVersion.Newer(NewVersion.TagOf("{\"tag_name\":\"v" + Program.Version + "\"}"), Program.Version)) bad.Add("the same version says 'is out'");
                bool big; try { big = NewVersion.Newer("v99999999999.1", "1.1.7"); } catch (OverflowException) { big = false; bad.Add("a 11-digit tag threw"); }
                if (!big && bad.Count == 0) bad.Add("a 11-digit tag wasn't read as newer");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("security: app versions (WinRAR 6.23 / 7.13, 7-Zip 24.09) and every Chromium flaw reaching Chrome", () =>
            {
                var bad = new List<string>(); var now = new DateTime(2026, 12, 2);
                if (PcSecure.VerCmp("7.13", "7.2") <= 0 || PcSecure.VerCmp("7.2", "7.13") >= 0 || PcSecure.VerCmp("7.13.0", "7.13") != 0 || PcSecure.VerCmp("24.09.00.0", "24.09") != 0) bad.Add("version compare");
                Func<string, string, bool> red = (name, ver) => PcSecure.AppRows(new List<PcSecure.App> { new PcSecure.App { Name = name, Version = ver } }, new List<PcSecure.Kev>(), now, false).Any(r => r[0] == "2");
                if (!red("WinRAR 7.12 (64-bit)", "7.12.0")) bad.Add("WinRAR 7.12 not red");
                if (red("WinRAR 7.13 (64-bit)", "7.13.0")) bad.Add("WinRAR 7.13 red");
                if (!red("WinRAR 6.22 (64-bit)", "6.22.0")) bad.Add("WinRAR 6.22 not red");
                if (!red("7-Zip 24.08 (x64)", "24.08")) bad.Add("7-Zip 24.08 not red");
                if (red("7-Zip 24.09 (x64)", "24.09")) bad.Add("7-Zip 24.09 red");
                if (red("7-Zip 25.01 (x64 edition)", "25.01.00.0")) bad.Add("7-Zip 25.01 red");
                var kev = PcSecure.Parse("{\"vulnerabilities\":[{\"cveID\":\"CVE-2026-9\",\"vendorProject\":\"Google\",\"product\":\"Chromium Mojo\",\"dateAdded\":\"2026-11-20\"}]}");
                var rows = PcSecure.AppRows(new List<PcSecure.App> { new PcSecure.App { Name = "Google Chrome", Version = "131.0", Installed = new DateTime(2026, 10, 1) } }, kev, now, true);
                if (!rows.Any(r => r[1] == "Google Chrome" && r[0] == "1")) bad.Add("a Chromium Mojo flaw didn't reach Chrome");
                // a damaged saved list reads as no list, never a crash
                foreach (var junk in new[] { "{\"vulnerabilities\":[{\"cveID\":\"x\",\"dateAdded\":\"2026-01-01\"", new string('[', 5000), "{\"vulnerabilities\":{}}", "\uFEFF" })
                    if (PcSecure.Parse(junk).Count > 1) bad.Add("junk list parsed");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("security: Patch Tuesday across a year end, and the later pause end time wins", () =>
            {
                var bad = new List<string>(); var none = new List<PcSecure.Kev>();
                if (PcSecure.LatestPatchTuesday(new DateTime(2027, 1, 5)) != new DateTime(2026, 12, 8) || PcSecure.LatestPatchTuesday(new DateTime(2027, 1, 12)) != new DateTime(2027, 1, 12)) bad.Add("January's Patch Tuesday");
                if (PcSecure.PatchRow(new DateTime(2027, 1, 5), new DateTime(2026, 12, 9), none, false)[0] != "0") bad.Add("December's update in early January isn't green");
                var two = PcSecure.PatchRow(new DateTime(2027, 1, 25), new DateTime(2026, 11, 20), none, false);
                if (two[0] != "2" || two[2].IndexOf("2 months", StringComparison.Ordinal) < 0 || two[2].IndexOf("December 2026", StringComparison.Ordinal) < 0) bad.Add("two months over the year end: " + two[2]);
                if (Security.Later("2026-11-01T00:00:00Z", "2026-12-15T00:00:00Z") != "2026-12-15T00:00:00Z" || Security.Later("2026-12-15T00:00:00Z", "") != "2026-12-15T00:00:00Z" || Security.Later("", "junk") != "") bad.Add("later of two");
                if (Security.PauseVerdict(Security.Later("2026-11-01T00:00:00Z", "2026-12-15T00:00:00Z"), false, new DateTime(2026, 12, 2))[0][0] != "1") bad.Add("an expired pause hid a running one");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("security: links and redirects stay off this PC and the LAN (SafeUrl, a redirect's TLS rows, a stream's pieces)", () =>
            {
                var bad = new List<string>();
                foreach (var u in new[] { "http://192.168.1.1/x", "https://localhost/", "http://169.254.169.254/latest", "http://[::1]/", "http://0x7f000001/", "https://user:pw@example.com/", "ftp://example.com/f", "http://router/", "https://nas.local/f" })
                    if (SpeedTest.SafeUrl(u)) bad.Add("SafeUrl took " + u);
                if (!SpeedTest.SafeUrl("https://speed.cloudflare.com/__down?bytes=1") || !SpeedTest.SafeUrl("http://8.8.8.8/x")) bad.Add("SafeUrl refused a public address");
                if (Toolkit.PublicOnly("127.0.0.1") || Toolkit.PublicOnly("10.1.2.3") || Toolkit.PublicOnly("100.64.0.1") || Toolkit.PublicOnly("") || !Toolkit.PublicOnly("8.8.8.8")) bad.Add("PublicOnly");
                if (!StreamCheck.AllowedFor("box.lan", new Uri("http://box.lan/live.m3u8")) || StreamCheck.AllowedFor("tv.example.com", new Uri("http://10.0.0.5/seg1.ts")) || StreamCheck.AllowedFor("tv.example.com", new Uri("file:///c:/x"))) bad.Add("stream host rule");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("QA 21 Dec round 3: schedule change, VPN trigger change, a minute online, postponement bounds, digits, off flows, caps, @on false, proposals, run ids, results", () =>
            {
                var bad = new List<string>(); string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-qa3-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Flows.Testing = true; Flows.DirOverride = System.IO.Path.Combine(tmp, "flows"); Flows.OutOverride = System.IO.Path.Combine(tmp, "out"); Flows.ResetForTest();
                var gaveUp0 = Flows.GaveUp; int gaveUps = 0; Flows.GaveUp = n => gaveUps++;
                try
                {
                    var day = DateTime.Today;
                    Func<string, string, string, Flows.Info> I = (name, when, run) => new Flows.Info { Name = name, M = new Flows.Meta { When = when, Run = run }, T = Flows.Trig.Parse(when) };
                    Func<Flows.Info, DateTime, Flows.Sig, int> due = (f, at, g) => Flows.Due(new List<Flows.Info> { f }, at, g).Count;
                    // BUG-21: 08:00 ran, then 09:00 - it runs at 09:00 today, once; back to 08:00 later - not again today
                    due(I("sched", "daily 08:00", ""), day.AddHours(5), new Flows.Sig());
                    int s1 = due(I("sched", "daily 08:00", ""), day.AddHours(8).AddMinutes(1), new Flows.Sig()), s2 = due(I("sched", "daily 09:00", ""), day.AddHours(8).AddMinutes(30), new Flows.Sig()),
                        s3 = due(I("sched", "daily 09:00", ""), day.AddHours(9).AddMinutes(1), new Flows.Sig()), s4 = due(I("sched", "daily 09:00", ""), day.AddHours(9).AddMinutes(20), new Flows.Sig()),
                        s5 = due(I("sched", "daily 08:00", ""), day.AddHours(10), new Flows.Sig()), s6 = due(I("sched", "daily 08:00", ""), day.AddDays(1).AddHours(8).AddMinutes(1), new Flows.Sig());
                    if (s1 != 1 || s2 != 0 || s3 != 1 || s4 != 0 || s5 != 0 || s6 != 1) bad.Add("BUG-21 schedule change: " + s1 + s2 + s3 + s4 + s5 + s6 + " (want 101001)");
                    // BUG-22: a network event waiting for a steady line, then the trigger becomes vpn - no run without a VPN event
                    due(I("netw", "network", "back"), day.AddHours(12), new Flows.Sig { NetChanged = true });
                    int n1 = due(I("netw", "vpn", "back"), day.AddHours(12).AddMinutes(2), new Flows.Sig()), n2 = due(I("netw", "vpn", "back"), day.AddHours(12).AddMinutes(10), new Flows.Sig());
                    if (n1 + n2 != 0) bad.Add("BUG-22 a vpn flow ran on the old network event");
                    // BUG-23: "once it's back" = a minute online without a break, not a minute since the drop
                    var dw = I("dropw", "drop", ""); var t13 = day.AddHours(13); var ev = new Flows.Sig { Online = false }; ev.Events.Add(new Ledger.E { Kind = "inet", Lv = 2, T = t13 }); due(dw, t13, ev);
                    var back = t13.AddMinutes(2); int o1 = due(dw, back, new Flows.Sig { OnlineSince = back }), o2 = due(dw, back.AddSeconds(30), new Flows.Sig { OnlineSince = back }), o3 = due(dw, back.AddSeconds(65), new Flows.Sig { OnlineSince = back });
                    if (o1 != 0 || o2 != 0 || o3 != 1) bad.Add("BUG-23 a minute online: " + o1 + o2 + o3 + " (want 001)");
                    // BUG-24: low disk every look never lets it settle - after 2 hours it stops waiting, said once
                    var dk = I("diskw", "disk 10", "back"); int dRuns = 0; var t14 = day.AddHours(14);
                    for (int i = 0; i <= 250; i++) dRuns += due(dk, t14.AddSeconds(30 * i), new Flows.Sig { DiskFreePct = 5 });
                    if (dRuns != 0 || gaveUps != 1) bad.Add("BUG-24 postponed: runs " + dRuns + ", said " + gaveUps + " (want 0, 1)");
                    // BUG-25: busy holds from passed days don't pile up
                    var held = (HashSet<string>)typeof(Flows).GetField("busyHeld", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
                    var bz = I("busyb", "daily 08:00", ""); var d3 = day.AddDays(-3); due(bz, d3.AddHours(5), new Flows.Sig());
                    due(bz, d3.AddHours(8).AddMinutes(1), new Flows.Sig { Busy = "game" }); due(bz, d3.AddDays(1).AddHours(8).AddMinutes(1), new Flows.Sig { Busy = "game" });
                    int heldNow = held.Count(z => z.StartsWith("busyb|", StringComparison.Ordinal));
                    Flows.Due(new List<Flows.Info>(), day.AddDays(9), new Flows.Sig());
                    if (heldNow != 1 || held.Count != 0) bad.Add("BUG-25 busy holds: " + heldNow + " then " + held.Count + " (want 1, 0)");
                    // BUG-26: other scripts' digits read as 0-9, and nothing throws
                    var ar = Flows.Trig.Parse("daily \u0660\u0668:\u0663\u0660"); var bn = Flows.Trig.Parse("weekly mon \u09E6\u09ED:\u09EA\u09EB"); var fa = Flows.Trig.Parse("every \u06F6\u06F0");
                    if (ar == null || ar.Text() != "daily 08:30" || bn == null || bn.Text() != "weekly mon 07:45" || fa == null || fa.Text() != "every 60") bad.Add("BUG-26 digits not read");
                    try { foreach (var w in new[] { "daily \u0660\u0668:\u0663\u0660\u0660", "daily \uFF10\uFF18:\uFF10\uFF10x", "idle \u0661\u0662\u0663\u0664\u0665\u0666\u0667\u0668\u0669\u0660\u0661\u0662", "daily 99999999999:00" }) if (Flows.Trig.Parse(w) != null && w.EndsWith("x", StringComparison.Ordinal)) bad.Add("BUG-26 took " + w); }
                    catch (Exception e) { bad.Add("BUG-26 Parse threw " + e.GetType().Name); }
                    Flows.Meta hm; Flows.Split("# @when daily \u06F0\u06F8:\u06F3\u06F0\necho x\n", out hm); if (hm.When != "daily 08:30") bad.Add("BUG-26 header when: " + hm.When);
                    // BUG-30: @on false / no / off / 0 = off; on / yes / true / 1 = on; anything else keeps the default
                    foreach (var w in new[] { "false", "FALSE", "no", "Off", "0" }) { Flows.Meta om; Flows.Split("# @on " + w + "\necho x\n", out om); if (om.On) bad.Add("BUG-30 '@on " + w + "' read as on"); }
                    foreach (var w in new[] { "true", "Yes", "on", "1", "maybe" }) { Flows.Meta om; Flows.Split("# @on " + w + "\necho x\n", out om); if (!om.On) bad.Add("BUG-30 '@on " + w + "' read as off"); }
                    // BUG-27: an off flow says no next run
                    Flows.Save("offd", new Flows.Meta { When = "daily 08:00", On = false }, "echo x\n");
                    var offI = Flows.List().FirstOrDefault(z => z.Name == "offd"); if (offI == null || offI.Next != DateTime.MinValue) bad.Add("BUG-27 off flow has a next time");
                    var fl = Flows.Answer("flow_list", new Dictionary<string, object>(), "Claude"); if (!fl.Item1 || fl.Item2.IndexOf("doesn't run by itself", StringComparison.Ordinal) < 0) bad.Add("BUG-27 flow_list: next run of an off flow");
                    // BUG-29: an event over today's cap doesn't wait for tomorrow behind the gap
                    var cw = new Flows.Info { Name = "capw", M = new Flows.Meta { When = "drop", Gap = 600, Cap = 1 }, T = Flows.Trig.Parse("drop") }; var t15 = day.AddHours(15);
                    Func<DateTime, bool, int> cAt = (at, e) => { var g = new Flows.Sig(); if (e) g.Events.Add(new Ledger.E { Kind = "inet", Lv = 2, T = at }); return due(cw, at, g); };
                    int c1 = cAt(t15, true), c2 = cAt(t15.AddSeconds(65), false), c3 = cAt(t15.AddMinutes(10), true), c4 = cAt(t15.AddMinutes(12), false), c5 = cAt(day.AddDays(1).AddHours(2), false);
                    if (c1 != 0 || c2 != 1 || c3 != 0 || c4 != 0 || c5 != 0) bad.Add("BUG-29 cap: " + c1 + c2 + c3 + c4 + c5 + " (want 01000)");
                    // BUG-32/33: a script of its own needs a name; a script with nothing to run isn't saved
                    var nn = Flows.Answer("flow_propose", new Dictionary<string, object> { { "script", "ping 1.1.1.1 3\n" } }, "Claude"); if (nn.Item1 || nn.Item2.IndexOf("name", StringComparison.Ordinal) < 0 || System.IO.File.Exists(Flows.FileOf("my-flow"))) bad.Add("BUG-32 no name: " + nn.Item2);
                    var em = Flows.Answer("flow_propose", new Dictionary<string, object> { { "name", "empty1" }, { "script", "# @when daily 08:00\n# @on 1\n# just a note\n#off ping 1.1.1.1 3\n\n" } }, "Claude"); if (em.Item1 || System.IO.File.Exists(Flows.FileOf("empty1"))) bad.Add("BUG-33 an empty flow was saved");
                    if (!Flows.Answer("flow_propose", new Dictionary<string, object> { { "ready", "lag-spike" } }, "Claude").Item1) bad.Add("BUG-32 a ready-made copy needs a name now");
                    // BUG-37/38: a failed run with no steps isn't "all fine"; a step failing inside a Repeat counts once
                    var fr0 = new Flows.Rec { Flow = "f", Worst = 3, Exit = 2 }; if (Flows.Found(fr0).IndexOf("didn't work", StringComparison.Ordinal) < 0) bad.Add("BUG-37 found: " + Flows.Found(fr0));
                    var fr1 = new Flows.Rec { Flow = "f", Worst = 2 }; fr1.Steps.Add(new Flows.Step { N = 1, Title = "Repeat", State = 2, Inherited = true }); fr1.Steps.Add(new Flows.Step { N = 2, Title = "ping", State = 2 });
                    if (Flows.Found(fr1) != "1 problem") bad.Add("BUG-38 found: " + Flows.Found(fr1));
                    // BUG-35: two flows in the same second get different run ids; an id kept by two flows is refused without flow=
                    var st0 = DateTime.Now; string ka = Flows.Keep(new Flows.Rec { Flow = "a1", Start = st0, Worst = 0, Output = "a" }, new Flows.Meta()), kb = Flows.Keep(new Flows.Rec { Flow = "b1", Start = st0, Worst = 0, Output = "b" }, new Flows.Meta());
                    if (System.IO.Path.GetFileName(ka) == System.IO.Path.GetFileName(kb)) bad.Add("BUG-35 same run id " + System.IO.Path.GetFileName(ka));
                    string same = System.IO.Path.GetFileName(ka); System.IO.Directory.CreateDirectory(System.IO.Path.Combine(Flows.OutDir, "b1", same)); System.IO.File.Copy(System.IO.Path.Combine(kb, "results.json"), System.IO.Path.Combine(Flows.OutDir, "b1", same, "results.json"));
                    var amb = Flows.Answer("flow_results", new Dictionary<string, object> { { "run", same } }, "Claude"); if (amb.Item1 || amb.Item2.IndexOf("more than one", StringComparison.Ordinal) < 0) bad.Add("BUG-35 an ambiguous id answered: " + amb.Item2);
                    if (!Flows.Answer("flow_results", new Dictionary<string, object> { { "run", same }, { "flow", "a1" } }, "Claude").Item1) bad.Add("BUG-35 id with flow= not found");
                    // BUG-34/36: the oldest of 905 kept runs (more than the 300 x 3 it looked at) is found by its id; a broken results.json hides only itself
                    string many = System.IO.Path.Combine(Flows.OutDir, "many"); string oldest = "";
                    for (int i = 0; i < 905; i++) { var at = DateTime.Now.AddMinutes(-i - 5); string id = at.ToString("yyyy-MM-dd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-" + i.ToString("000", System.Globalization.CultureInfo.InvariantCulture); string rd = System.IO.Path.Combine(many, id); System.IO.Directory.CreateDirectory(rd); System.IO.File.WriteAllText(System.IO.Path.Combine(rd, "results.json"), i == 1 ? "{\"flow\":\"many\",\"started\":\"20" : "{\"flow\":\"many\",\"started\":\"" + at.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "\",\"result\":\"fine\",\"found\":\"all fine\"}"); oldest = id; }
                    var old = Flows.Answer("flow_results", new Dictionary<string, object> { { "run", oldest }, { "flow", "many" } }, "Claude"); if (!old.Item1) bad.Add("BUG-34 an old run wasn't found: " + old.Item2);
                    List<Flows.Kept> kept = null; try { kept = Flows.Runs("many", 10); } catch (Exception e) { bad.Add("BUG-36 Runs threw " + e.GetType().Name); }
                    if (kept != null && kept.Count != 10) bad.Add("BUG-36 a broken file hid others: " + kept.Count);
                }
                finally { Flows.GaveUp = gaveUp0; Flows.Testing = false; Flows.DirOverride = null; Flows.OutOverride = null; Flows.ResetForTest(); try { System.IO.Directory.Delete(tmp, true); } catch (System.IO.IOException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
