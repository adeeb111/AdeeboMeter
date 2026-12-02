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
        }
    }
}
