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
            Func<string, int[]> p = s => { var m = Regex.Match(s ?? "", @"(\d+)(?:\.(\d+))?(?:\.(\d+))?"); return !m.Success ? null : new[] { int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0, m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0 }; };
            var a = p(tag); var b = p(mine); if (a == null || b == null) return false;
            for (int i = 0; i < 3; i++) if (a[i] != b[i]) return a[i] > b[i];
            return false;
        }
        // at start and once a day from the app's slow tick; the request itself happens at most once a week
        public static void Tick()
        {
            if (!Applies) { Latest = ""; return; }
            string saved = ""; DateTime at = DateTime.MinValue;
            try { if (System.IO.File.Exists(File)) { var f = System.IO.File.ReadAllText(File).Split('|'); if (f.Length == 2) { saved = f[0]; DateTime.TryParse(f[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out at); } } } catch (IOException) { }
            Latest = Newer(saved, Program.Version) ? saved.TrimStart('v') : "";
            if ((DateTime.UtcNow - at).TotalDays < 7) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string j = HttpSmall.Get("https://api.github.com/repos/adeeb111/AdeeboMeter/releases/latest", 64, null, null) ?? "";
                    var m = Regex.Match(j, "\"tag_name\"\\s*:\\s*\"(v?[0-9.]{1,20})\""); if (!m.Success) return;
                    System.IO.File.WriteAllText(File, m.Groups[1].Value + "|" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    Latest = Newer(m.Groups[1].Value, Program.Version) ? m.Groups[1].Value.TrimStart('v') : "";
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("new version check: " + Draw.Trunc(e.Message, 80)); }
            });
        }
    }
}
