// AdeeboMeter's window on Linux - the few names the shared look and the languages expect, in this program's form: settings, logs, files.
using System;
using System.Collections.Generic;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace System.Windows.Forms { static class SystemInformation { public static bool HighContrast, TerminalServerSession, UIEffectsEnabled = true; } }
namespace System.Management { }
namespace Microsoft.Win32 { }

namespace AdeeboMeter
{
    // the window's own choices, in the user's folder; the engine's are in /etc/adeebometer.conf
    static class Cfg
    {
        public static int Zoom = 100, Theme = -1, W = 1040, H = 760; public static string TextFont = "brand", Layout = "sidebar", Lang = ""; public static bool BigWidget = false, Max, Corner; public static int CornerX = int.MinValue, CornerY = int.MinValue;   /* Theme: -1 as the system, 0 light, 1 dark, 2.. the four palettes */
        public static string Dir { get { string d = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"); return Path.Combine(string.IsNullOrEmpty(d) || d[0] != '/' ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config") : d, "adeebometer"); } }
        static string File1 { get { return Path.Combine(Dir, "window.conf"); } }
        public static void Load()
        {
            try
            {
                if (File.Exists(File1)) foreach (var l in File.ReadAllLines(File1))
                    {
                        int i = l.IndexOf('='), n; if (i < 0) continue; string k = l.Substring(0, i), v = l.Substring(i + 1); bool num = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                        if (k == "zoom" && num) Zoom = Math.Max(80, Math.Min(175, n)); else if (k == "theme" && num && n >= -1 && n < 6) Theme = n; else if (k == "w" && num) W = Math.Max(760, Math.Min(8000, n)); else if (k == "h" && num) H = Math.Max(480, Math.Min(8000, n)); else if (k == "max") Max = v == "1"; else if (k == "corner") Corner = v == "1"; else if (k == "cornerx" && num) CornerX = n; else if (k == "cornery" && num) CornerY = n; else if (k == "text" && (v == "brand" || v == "reading")) TextFont = v; else if (k == "lang" && L.Languages.Any(x => x[0] == v)) Lang = v;
                    }
            }
            catch (IOException e) { Program.Log("settings: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("settings: " + e.Message); }
            if (Lang == "") { string s = Environment.GetEnvironmentVariable("LC_ALL") ?? ""; if (s == "") s = Environment.GetEnvironmentVariable("LC_MESSAGES") ?? ""; if (s == "") s = Environment.GetEnvironmentVariable("LANG") ?? ""; s = s.Length >= 2 ? s.Substring(0, 2) : ""; Lang = L.Languages.Any(x => x[0] == s) ? s : "en"; }
        }
        public static void Save()
        {
            try { Directory.CreateDirectory(Dir); string t = File1 + ".tmp"; File.WriteAllLines(t, new[] { "zoom=" + Zoom, "theme=" + Theme, "w=" + W, "h=" + H, "max=" + (Max ? 1 : 0), "corner=" + (Corner ? 1 : 0), "cornerx=" + CornerX.ToString(CultureInfo.InvariantCulture), "cornery=" + CornerY.ToString(CultureInfo.InvariantCulture), "text=" + TextFont, "lang=" + Lang }); File.Move(t, File1, true); }
            catch (IOException e) { Program.Log("settings: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("settings: " + e.Message); }
        }
    }
    static partial class Program
    {
        public static bool SystemDark = true; public static int ForceTheme { get { return Cfg.Theme; } }
        public static bool WantDark() { return Cfg.Theme < 0 ? SystemDark : Cfg.Theme == 1 || Cfg.Theme >= 2 && Theme.PaletteDark[Cfg.Theme - 2]; }
        public static void Log(string s) { if (Verbose) Console.Error.WriteLine(s); } public static bool Verbose;
    }
    static class Native { public static IntPtr AddFontMemResourceEx(IntPtr p, uint n, IntPtr r, out uint c) { c = 0; return IntPtr.Zero; } }
    static class Lines { public static void LangChanged() { } }
    static partial class Draw { public static TextRenderingHint WindowText { get { return TextRenderingHint.AntiAlias; } } public static TextRenderingHint ImageText { get { return TextRenderingHint.AntiAlias; } } public const int Contrast = 0; }
    static class Knowledge
    {
        // tools/list.txt and tools/names.txt, as they are
        public static string File(string name) { using (var r = new StreamReader(typeof(Knowledge).Assembly.GetManifestResourceStream("AdeeboMeter." + name + ".txt"))) return r.ReadToEnd(); }
        // the app's own table, then this window's few extra texts (words.txt: English, then fr es ar bn zh, one tab between)
        public static string RawText(string name)
        {
            string t; using (var s = typeof(Knowledge).Assembly.GetManifestResourceStream("AdeeboMeter.knowledge." + name + ".gz")) { if (s == null) return ""; using (var z = new GZipStream(s, CompressionMode.Decompress)) using (var r = new StreamReader(z, Encoding.UTF8)) t = r.ReadToEnd(); }
            if (!name.StartsWith("lang-", StringComparison.Ordinal)) return t; int col = Array.IndexOf(new[] { "fr", "es", "ar", "bn", "zh" }, name.Substring(5)) + 1; var b = new StringBuilder(t); b.Append('\n');
            foreach (var l in RawText("words").Split('\n')) { var f = l.TrimEnd('\r').Split('\t'); if (f.Length == 6 && f[0] != "" && f[0][0] != '#') b.Append(f[0]).Append('\t').Append(f[col]).Append('\n'); }
            return b.ToString();
        }
    }

    // The engine speaks plain English. Its sentences are the app's own, so they are looked up here - with their numbers and names taken
    // out ("{0}") and put back in. One that has no translation stays English, as tool results do everywhere
    static class Say
    {
        static string lang = ""; static readonly Dictionary<string, string> done = new Dictionary<string, string>(StringComparer.Ordinal); static List<KeyValuePair<Regex, string>> forms;
        public static string It(string s)
        {
            if (string.IsNullOrEmpty(s) || L.Code == "en") return s ?? ""; lock (done)
            {
                if (lang != L.Code) { lang = L.Code; done.Clear(); forms = null; } string r; if (done.TryGetValue(s, out r)) return r; r = One(s);
                if (r == null) { var parts = Regex.Split(s, @"(?<=[.!?])\s+(?=[A-Z])"); r = parts.Length > 1 ? string.Join(L.Code == "zh" ? "" : " ", parts.Select(p => One(p) ?? p)) : s; }
                if (done.Count > 2000) done.Clear(); return done[s] = r;
            }
        }
        static string One(string s)
        {
            foreach (var t in new[] { s, s.Replace("This device", "This PC").Replace("this device", "this PC") }) { string r = L.T(t); if (r != t) return r; if (t.EndsWith(".", StringComparison.Ordinal)) { r = L.T(t.Substring(0, t.Length - 1)); if (r != t.Substring(0, t.Length - 1)) return r + (L.Code == "zh" ? "。" : "."); } }
            if (forms == null) forms = Forms(); string pc = s.Replace("This device", "This PC").Replace("this device", "this PC");
            foreach (var f in forms) { var m = f.Key.Match(pc); if (!m.Success) continue; string to = L.T(f.Value); if (to == f.Value) continue; return Regex.Replace(to, @"\{(\d)\}", x => { var g = m.Groups["a" + x.Groups[1].Value]; string v = g.Success ? g.Value : ""; return L.Iso(Regex.IsMatch(v, "[a-z]{3}") ? One(v) ?? v : v); }); }
            return null;
        }
        // the sentences with a gap, the most telling first: many letters around few gaps
        static List<KeyValuePair<Regex, string>> Forms()
        {
            var l = new List<KeyValuePair<Regex, string>>(); foreach (var line in Knowledge.RawText("lang-" + L.Code).Split('\n'))
            {
                int t = line.IndexOf('\t'); if (t <= 0 || line[0] == '#') continue; string k = line.Substring(0, t); if (!k.Contains("{0}") || Regex.Replace(k, @"\{\d\}", "").Count(char.IsLetter) < 12 || k.Contains("{0:")) continue;
                var seen = new HashSet<string>(); string p = Regex.Replace(Regex.Escape(k), @"\\\{(\d)}", m => seen.Add(m.Groups[1].Value) ? "(?<a" + m.Groups[1].Value + ">.+?)" : @"\k<a" + m.Groups[1].Value + ">"); l.Add(new KeyValuePair<Regex, string>(new Regex("^" + p + "$", RegexOptions.CultureInvariant), k));
            }
            return l.OrderByDescending(x => Regex.Replace(x.Value, @"\{\d\}", "").Length).ToList();
        }
    }
}
