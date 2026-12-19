// "A new version is out" (1.1.8, plan 7): one anonymous request a week to GitHub's public "latest release" address - no
// identifier, nothing about this PC (the app's version is in the User-Agent, like every request it makes). Off unless you
// switch it on (Settings > Privacy & online lookups); never for Store installs (the Store updates them); no pop-up - a
// line in Settings and in the tray menu.
using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static class NewVersion
    {
        public static volatile string Latest = "";   /* "1.1.9" when a newer one is out, else "" */
        static string File { get { return Path.Combine(Program.DataDir, "newversion.txt"); } }
        public static bool Applies { get { return Cfg.NewVer && !Program.Packaged && !Policy.NoOnline; } }
        // "1.1.10" > "1.1.9"; a tag like "v1.2" works too
        public static bool Newer(string tag, string mine)
        {
            Func<string, int[]> p = s => { var m = Regex.Match(s ?? "", @"(\d{1,9})(?:\.(\d{1,9}))?(?:\.(\d{1,9}))?"); return !m.Success ? null : new[] { int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0, m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0 }; };   /* 9 digits a part at most: a 10-digit tag can't overflow int.Parse on the UI tick */
            var a = p(tag); var b = p(mine); if (a == null || b == null) return false;
            for (int i = 0; i < 3; i++) if (a[i] != b[i]) return a[i] > b[i];
            return false;
        }
        // the release's tag from GitHub's answer; "" when there is none or it isn't a plain release number ("1.2.0-rc1" is a test build)
        internal static string TagOf(string json)
        {
            var m = Regex.Match(json ?? "", "\"tag_name\"\\s*:\\s*\"(v?[0-9]{1,9}(?:\\.[0-9]{1,9}){0,3})\"");
            return m.Success ? m.Groups[1].Value : "";
        }
        static DateTime lastTry = Program.LastTried("newver");   /* offline or a broken answer: asked again after a day, not on every hourly tick */
        // at start and about once an hour from the app's slow tick; the request itself happens at most once a week
        public static void Tick()
        {
            if (!Applies) { Latest = ""; return; }
            string saved = ""; DateTime at = DateTime.MinValue;
            try { if (System.IO.File.Exists(File)) { var f = System.IO.File.ReadAllText(File).Split('|'); if (f.Length == 2) { saved = f[0]; DateTime.TryParse(f[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out at); } } } catch (IOException) { } catch (UnauthorizedAccessException) { }
            Latest = Newer(saved, Program.Version) ? saved.TrimStart('v') : "";
            if (Clock.Since(at).TotalDays < 7 || Clock.Since(lastTry).TotalDays < 1) return;
            lastTry = DateTime.UtcNow; Program.MarkTried("newver");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string j = HttpSmall.Get("https://api.github.com/repos/adeeb111/AdeeboMeter/releases/latest", 64, null, null) ?? "";
                    if (j.IndexOf("\"tag_name\"", StringComparison.Ordinal) < 0) return;   /* not GitHub's answer (a sign-in page, an error) */
                    string tag = TagOf(j);   /* a tag with a suffix is never "is out" - remembered as none until next week */
                    System.IO.File.WriteAllText(File, tag + "|" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    Latest = Newer(tag, Program.Version) ? tag.TrimStart('v') : "";
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("new version check: " + Draw.Trunc(e.Message, 80)); }
            });
        }
    }
}
