// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace AdeeboMeter
{
    // 19 Dec (H10-18): the website area had a name in the list and no checks behind it. What the app carries of the site:
    // the Network Lab page inside the exe, and which web addresses the app will open.
    static partial class SelfTest
    {
        static partial void SiteTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("site: the Network Lab page inside the exe is whole", () =>
            {
                var rs = typeof(LabLink).Assembly.GetManifestResourceStream("AdeeboMeter.lab.html.gz");
                if (rs == null) throw new InvalidOperationException("lab.html isn't in the exe");
                string html; using (rs) using (var z = new GZipStream(rs, CompressionMode.Decompress)) using (var rd = new StreamReader(z, Encoding.UTF8)) html = rd.ReadToEnd();
                if (html.Length < 10000 || html.IndexOf("</html>", StringComparison.OrdinalIgnoreCase) < 0) throw new InvalidOperationException("lab.html is cut short (" + html.Length + " characters)");
            });
            T("site: the app opens its own site and the pages it names - nothing that only looks like them", () =>
            {
                foreach (var ok in new[] { "https://adeebometer.com/", "https://adeebometer.com/?v=1.1.9#update", "https://www.bbc.com/sport/football" })
                    if (!Crash.Allowed(ok)) throw new InvalidOperationException("refused: " + ok);
                foreach (var no in new[] { "http://adeebometer.com/", "https://adeebometer.com.evil.example/", "https://evil.example/adeebometer.com", "https://user@adeebometer.com/", "https://adeebometer.com:8443/", "https://www.bbc.com/news" })
                    if (Crash.Allowed(no)) throw new InvalidOperationException("opened: " + no);
            });
        }
    }
}
