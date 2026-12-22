using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 1.1.9 readiness pass, core: settings held at start, reinstall over a running helper, recordings kept on an update
    static partial class SelfTest
    {
        static partial void R119CoreTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("r119 core: settings held at start - a second save still keeps the real file", () =>
            {
                var bad = new List<string>();
                string disk = "theme=dark\r\nlang=fr\r\nwidget=1\r\n", start = "theme=auto\r\nlang=en\r\nwidget=1\r\n";
                string mine1 = "theme=auto\r\nlang=en\r\nwidget=0\r\n", mine2 = "theme=auto\r\nlang=en\r\nwidget=1\r\n";
                string one = AppCtx.MergeHeld(disk, start, mine1), two = AppCtx.MergeHeld(one, mine1, mine2);
                if (!one.Contains("widget=0") || !one.Contains("theme=dark") || !one.Contains("lang=fr")) bad.Add("first save: " + one);
                if (!two.Contains("widget=1") || !two.Contains("theme=dark") || !two.Contains("lang=fr")) bad.Add("second save: " + two);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 core: settings held at start - every saved destination stays", () =>
            {
                Func<string, string> pins = t => string.Join(",", t.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith("pin=", StringComparison.Ordinal)).Select(l => l.Substring(4)));
                string disk = "pin=a.com\r\npin=b.com\r\ntheme=dark\r\n", start = "theme=auto\r\n";
                string add = AppCtx.MergeHeld(disk, start, "theme=auto\r\npin=c.com\r\n"), del = AppCtx.MergeHeld(add, "theme=auto\r\npin=c.com\r\n", "theme=auto\r\n"), same = AppCtx.MergeHeld(disk, start, start);
                string got = pins(add) + " / " + pins(del) + " / " + pins(same);
                if (got != "a.com,b.com,c.com / a.com,b.com / a.com,b.com") throw new InvalidOperationException(got);
            });
            T("r119 core: install over an exe in use, and path recordings kept on an update", () =>
            {
                string root = Path.Combine(Path.GetTempPath(), "am-r119core-" + Guid.NewGuid().ToString("N").Substring(0, 8)), ag = Path.Combine(root, "agent"), v1 = Path.Combine(root, "1.0"), v2 = Path.Combine(root, "2.0");
                try
                {
                    Directory.CreateDirectory(Path.Combine(v1, "mtr")); Directory.CreateDirectory(v2);
                    string src = Path.Combine(root, "new.bin"), dst = Path.Combine(v2, "x.exe"); File.WriteAllText(src, "new"); File.WriteAllText(dst, "old");
                    /* a running exe refuses writing and allows a rename - an open handle that shares read and delete does the same */
                    using (new FileStream(dst, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) Setup.CopyOver(src, dst, ag);
                    if (File.ReadAllText(dst) != "new") throw new InvalidOperationException("the new exe isn't in place");
                    if (Directory.GetFiles(ag, "old-*.exe").Length != 1) throw new InvalidOperationException("the exe in use wasn't set aside");
                    File.WriteAllText(Path.Combine(v1, "mtr", "mtr-a.csv"), "1"); Setup.KeepRecordings(v1, v2);
                    if (!File.Exists(Path.Combine(v2, "mtr", "mtr-a.csv"))) throw new InvalidOperationException("the recording was left behind");
                }
                finally { try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            });
        }
    }
}
