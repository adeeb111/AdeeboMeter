// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 19 Dec PC review fixes - checks and verdicts
    static partial class SelfTest
    {
        static partial void Pc19aTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("pc19: Where's the break - a sign-in page is looked for whenever names work; only a redirect or a form counts when the way out works", () =>
            {
                var bad = new List<string>();
                if (BreakCheck.SignInKind(302, "") != BreakCheck.SignRedirect) bad.Add("302");
                if (BreakCheck.SignInKind(200, "Microsoft Connect Test") != BreakCheck.SignNone) bad.Add("Windows' own text");
                if (BreakCheck.SignInKind(200, "<html><form action=login>") != BreakCheck.SignForm) bad.Add("a form");
                if (BreakCheck.SignInKind(200, "<html><body>blocked</body></html>") != BreakCheck.SignPage) bad.Add("a page");
                if (BreakCheck.SignInKind(200, "Proxy error - see http://proxy/help") != BreakCheck.SignNone) bad.Add("a bare http is a sign-in page");
                if (BreakCheck.SignInKind(200, null) != BreakCheck.SignNone) bad.Add("null body");
                if (!BreakCheck.IsSignIn(BreakCheck.SignRedirect, true) || !BreakCheck.IsSignIn(BreakCheck.SignForm, true)) bad.Add("a hotel portal behind open 443 missed");
                if (BreakCheck.IsSignIn(BreakCheck.SignPage, true)) bad.Add("a block page with the way out working counted");
                if (!BreakCheck.IsSignIn(BreakCheck.SignPage, false)) bad.Add("a page with the way out failing missed");
                if (BreakCheck.IsSignIn(BreakCheck.SignNone, false)) bad.Add("nothing counted");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: Why didn't it join - a router not pinged yet doesn't grey a measured internet", () =>
            {
                var bad = new List<string>();
                Func<string, string, string[]> row = (lv, name) => new[] { lv, name, "", "", "m" };
                var v = EngPack.JoinVerdict(new List<string[]> { row("0", "1. Link"), row("3", "2. Network sign-in (802.1X)"), row("0", "3. Address (DHCP)"), row("3", "4. Router"), row("0", "5. Names (DNS)"), row("0", "6. Internet") }, "");
                if (v[0] != "0" || v[2].IndexOf("reaches the internet", StringComparison.Ordinal) < 0 || v[2].IndexOf("router", StringComparison.Ordinal) < 0) bad.Add("router unknown, internet fine: " + v[0] + " " + v[2]);
                v = EngPack.JoinVerdict(new List<string[]> { row("0", "1. Link"), row("0", "4. Router"), row("3", "6. Internet") }, "");
                if (v[0] != "3") bad.Add("internet not checked must stay grey: " + v[0]);
                v = EngPack.JoinVerdict(new List<string[]> { row("0", "1. Link"), row("0", "6. Internet") }, "");
                if (v[0] != "0" || v[2].IndexOf("every step", StringComparison.Ordinal) < 0) bad.Add("all fine");
                v = EngPack.JoinVerdict(new List<string[]> { row("2", "1. Link") }, "the link");
                if (v[0] != "2") bad.Add("a stop is red");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: restart Explorer - an explorer whose path can't be read is never doubled", () =>
            {
                var bad = new List<string>(); string sh = @"C:\Windows\explorer.exe";
                if (CareFix.ExplorerKind(@"C:\WINDOWS\explorer.exe", sh) != 1) bad.Add("case");
                if (CareFix.ExplorerKind(@"\\?\C:\Windows\explorer.exe", sh) != 1) bad.Add(@"\\?\ form");
                if (CareFix.ExplorerKind("", sh) != 2 || CareFix.ExplorerKind(null, sh) != 2) bad.Add("unreadable path");
                if (CareFix.ExplorerKind(@"C:\Tools\explorer.exe", sh) != 0) bad.Add("a same-named program");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: tool memory - an unreadable file is put aside, not a block on every save", () =>
            {
                var bad = new List<string>(); string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-pc19a-" + Guid.NewGuid().ToString("N"));
                System.IO.Directory.CreateDirectory(dir);
                try
                {
                    string f = System.IO.Path.Combine(dir, "tool-results.json"); System.IO.File.WriteAllText(f, "{broken");
                    var day = new DateTime(2026, 12, 19);
                    if (!ToolMemory.MoveAside(f, day)) bad.Add("not moved");
                    if (System.IO.File.Exists(f) || !System.IO.File.Exists(f + ".bad-20261219")) bad.Add("not put aside as .bad-date");
                    System.IO.File.WriteAllText(f, "{again"); if (!ToolMemory.MoveAside(f, day) || System.IO.File.ReadAllText(f + ".bad-20261219") != "{again") bad.Add("a second one the same day");
                    if (!ToolMemory.MoveAside(f, day)) bad.Add("no file left is fine");
                }
                finally { try { System.IO.Directory.Delete(dir, true); } catch (System.IO.IOException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: Is this PC secure - lists turned off are a choice, not unknown, and never counted twice", () =>
            {
                var bad = new List<string>();
                Func<string, string, string, string[]> row = (lv, name, val) => new[] { lv, name, val, "", "i", "" };
                var v = PcSecure.Verdict(new List<string[]> { row("0", "Firewall", "on"), row("3", "Apps with attacked flaws", "no list yet - turn on Security lists"), row("3", "CISA's list", "off - nothing is downloaded") }, false);
                if (v[0][0] != "0" || v[0][2].IndexOf("couldn't", StringComparison.Ordinal) >= 0 || v[0][2].IndexOf("aren't compared", StringComparison.Ordinal) < 0) bad.Add("off: " + v[0][0] + " " + v[0][2]);
                v = PcSecure.Verdict(new List<string[]> { row("0", "Firewall", "on"), row("3", "Apps with attacked flaws", "no list from the last six weeks - the one kept is too old"), row("3", "CISA's list", "900 flaws, fetched 1 Oct 2026 - too old to compare") }, false);
                if (v[0][0] != "3" || v[0][2].IndexOf(" 1 part couldn't", StringComparison.Ordinal) < 0) bad.Add("too old counted twice: " + v[0][2]);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: small verdicts - unknown minutes aren't rough, a stopped ping is grey, ms under a second, Wi-Fi out of range isn't a failed sign-in", () =>
            {
                var bad = new List<string>();
                if (OverTime.Rough(3) || !OverTime.Rough(2) || OverTime.Rough(1)) bad.Add("rough minute rule");
                if (SysTools.PingLevel(0, 0) != 3 || SysTools.PingLevel(0, 5) != 2 || SysTools.PingLevel(3, 5) != 1 || SysTools.PingLevel(5, 5) != 0) bad.Add("ping levels");
                if (Toolkit.WaitText(800) != "800 ms" || Toolkit.WaitText(3000) != "3 s" || Toolkit.WaitText(2500) != "2.5 s") bad.Add("wait text " + Toolkit.WaitText(800) + " / " + Toolkit.WaitText(2500));
                if (HwTests.MB != 1e6) bad.Add("disk MB/s isn't decimal like its ceiling");
                if (!WinEvidence.NotSignIn(8002, "WLAN AutoConfig service failed to connect.\r\nFailure Reason: The specific network is not available.\r\nRSSI: -90")) bad.Add("out of range read as a failed sign-in");
                if (WinEvidence.NotSignIn(8002, "Failure Reason: Explicit Eap failure received")) bad.Add("an EAP failure dropped");
                if (WinEvidence.NotSignIn(15514, "Reason: The network is not available")) bad.Add("a wired failure dropped");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: plan calculator - \"2 hd streams\" is 2 hd, \"video calls\" are calls", () =>
            {
                var bad = new List<string>();
                var want = new Dictionary<string, string> { { "hd streams", "hd" }, { "hd", "hd" }, { "video calls", "call" }, { "4k tvs", "4k" }, { "streams", "stream" }, { "gaming", "game" }, { "netflix", "hd" }, { "zoom meetings", "call" }, { "toaster", "" } };
                foreach (var kv in want) { string got = Calc.PlanItem(kv.Key); if (got != kv.Value) bad.Add(kv.Key + " -> " + got); }
                var rows = Calc.Plan("300 Mbps", "", "2 hd streams, 1 call");
                var counted = rows.FirstOrDefault(r => r.Length > 2 && r[1] == "Counted");
                if (counted == null || counted[2].IndexOf("2 hd", StringComparison.Ordinal) < 0 || counted[2].IndexOf("not known", StringComparison.Ordinal) >= 0) bad.Add("plan: " + (counted == null ? "no Counted row" : counted[2]));
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
