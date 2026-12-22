// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// 22 Dec: the file part of an update, apart from Windows (registry, shortcut, running copies: Setup.cs), so the self-test can cut it
// off after every step in a made-up folder. The rules: nothing half-written ever has its real name; the program in use is not
// touched; the newest whole settings win and the ones that lose are kept; older versions go only after the new one has run a while.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static class SetupFiles
    {
        internal const string Exe = "AdeeboMeter.exe", Settings = "AdeeboMeter.settings", Policy = "AdeeboMeter.policy", Door = "AdeeboMeter.forward";
        static bool Same(string a, string b) { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        static Version VerOf(string dir) { Version v; return Version.TryParse(Path.GetFileName(dir.TrimEnd('\\')), out v) ? v : new Version(0, 0); }
        // carry-over (100-bug:178): only AdeeboMeter's own version folders (a version number for a name, with AdeeboMeter.exe, a copy of it
        // cut off, or nothing in it) - any other folder someone put under the install folder is left alone
        internal static List<string> Versions(string root)
        {
            if (!Directory.Exists(root)) return new List<string>();
            return Directory.GetDirectories(root).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^\d+(\.\d+){1,3}$") && (File.Exists(Path.Combine(d, Exe)) || Directory.GetFileSystemEntries(d).All(f => Path.GetFileName(f).Equals(Exe + ".part", StringComparison.OrdinalIgnoreCase)))).ToList();
        }

        // ---------------------------------------------------------------- settings
        internal sealed class Found { public string File, Text; public DateTime When; public int Rank; }
        // 2 whole (the last line every version since 1.1.8 writes is there), 1 reads as settings but from an older version, 0 no settings:
        // empty, junk, cut off in the middle of a line, or only the few lines an installer wrote. A file in use is tried again, then said
        internal static int Rank(string file, out string text)
        {
            int st = SafeFile.Judge(file, AppCtx.SettingLine, out text);
            for (int i = 0; i < 4 && st == SafeFile.Locked; i++) { System.Threading.Thread.Sleep(250); st = SafeFile.Judge(file, AppCtx.SettingLine, out text); }
            if (st == SafeFile.Locked) throw new IOException(L.T("Your settings file is in use by another program. Try again in a minute."));
            if (st != SafeFile.Good || !text.EndsWith("\n", StringComparison.Ordinal)) return 0;
            var l = text.Split('\n'); return l.Any(z => z.StartsWith("setupuses=", StringComparison.Ordinal)) ? 2 : l.Count(z => z.IndexOf('=') > 0) >= 10 ? 1 : 0;
        }
        // an older version reads its settings once, at its start, and goes on without them when it can't: it waits until they can be read
        internal static bool Free(string file, int ms)
        {
            var w = System.Diagnostics.Stopwatch.StartNew(); string t;
            while (SafeFile.Judge(file, AppCtx.SettingLine, out t) == SafeFile.Locked) { if (w.ElapsedMilliseconds >= ms) return false; System.Threading.Thread.Sleep(250); }
            return true;
        }
        // a settings file, or its backup when it is damaged (a missing one is a reset: its backup isn't brought back)
        internal static Found Look(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            foreach (var f in new[] { file, file + ".bak" })
            {
                if (!File.Exists(f)) { if (f == file && !File.Exists(file + ".damaged")) return null; continue; }
                string t; int r = Rank(f, out t); if (r > 0) return new Found { File = f, Text = t, When = File.GetLastWriteTimeUtc(f), Rank = r };
            }
            return null;
        }
        static Found Best(IEnumerable<Found> l) { return l.Where(z => z != null).OrderByDescending(z => z.Rank).ThenByDescending(z => z.When).FirstOrDefault(); }
        internal static Found Newest(string root, string other) { return Best(Versions(root).Select(d => Look(Path.Combine(d, Settings))).Concat(new[] { Look(other) })); }
        static string NoAuto(string t) { return string.Join("\n", (t ?? "").Replace("\r", "").Split('\n').Where(z => z != "" && !z.StartsWith("autostart=", StringComparison.Ordinal))); }
        // a settings file about to go or be replaced stays beside the new one as <name>.<why> (a number more when another one has that name)
        static void Keep(string file, string dst, string why)
        {
            if (!File.Exists(file)) return; var b = File.ReadAllBytes(file); if (NoAuto(Encoding.UTF8.GetString(b)) == "") return;
            for (int i = 1; i < 100; i++)
            {
                string to = Path.Combine(dst, Settings + "." + why + (i == 1 ? "" : "-" + i.ToString(CultureInfo.InvariantCulture)));
                if (File.Exists(to)) { if (File.ReadAllBytes(to).SequenceEqual(b)) return; continue; }
                SafeFile.WriteNew(to, b); return;
            }
        }

        // ---------------------------------------------------------------- the update: files first, then point(exe) - shortcut and Settings > Apps
        // cur: the folder of the version installed now (or null); other: the settings of a copy that starts with Windows from elsewhere;
        // last: the settings of a copy run without installing. at(step) is the self-test's place to cut
        internal static string Update(string root, string version, string self, string cur, string other, string last, bool auto, Action<string> point, Action<string> at)
        {
            at = at ?? (z => { }); string dst = Path.Combine(root, version), exe = Path.Combine(dst, Exe), set = Path.Combine(dst, Settings);
            Directory.CreateDirectory(dst); at("folder");
            if (!Same(self, exe)) Setup.CopyOver(self, exe, Path.Combine(root, "agent"), at);
            at("exe");
            var mine = Look(set); var best = Best(Versions(root).Where(d => !Same(d, dst)).Select(d => Look(Path.Combine(d, Settings))).Concat(new[] { mine, mine == null ? Look(other) : null })) ?? Look(last);
            string text = "autostart=" + (auto ? "1" : "0") + "\r\n" + (best == null ? "" : string.Join("\r\n", best.Text.Replace("\r", "").Split('\n').Where(z => z != "" && !z.StartsWith("autostart=", StringComparison.Ordinal))) + "\r\n");
            string had = File.Exists(set) ? File.ReadAllText(set) : null;
            if (had != text) { if (had != null && NoAuto(had) != NoAuto(text)) { Keep(set, dst, "before-update"); at("kept"); } SafeFile.WriteText(set, text); }
            at("settings");
            // an IT team's policy beside the old exe comes along; one changed there since a cut-off update wins over the copy
            string from = cur != null && !Same(cur, dst) ? cur : cur != null ? null : Versions(root).Where(d => !Same(d, dst)).OrderByDescending(VerOf).FirstOrDefault();
            if (from != null && File.Exists(Path.Combine(from, Policy)))
            {
                string a = Path.Combine(from, Policy), b = Path.Combine(dst, Policy);
                if (!File.Exists(b) || File.GetLastWriteTimeUtc(a) > File.GetLastWriteTimeUtc(b)) SafeFile.WriteBytes(b, File.ReadAllBytes(a));
            }
            at("policy");
            // a virus scanner may have taken the new file by now: then nothing is pointed at it
            if (!File.Exists(exe) || new FileInfo(exe).Length != new FileInfo(self).Length) throw new IOException("the new program file is gone", unchecked((int)0x800700E1));
            point(exe); at("point");
            return exe;
        }

        // ---------------------------------------------------------------- older versions, once the new one has run a while
        // pointed(dir): does Windows still start something from that folder? Then it stays. door: AI assistants are on - one set up under
        // 1.1.8 starts <old folder>\AdeeboMeter.exe --mcp, so that name stays, as a link to the new program (no second copy on the disk)
        internal static int Tidy(string root, string version, Func<string, bool> pointed, bool door, Action<string> at)
        {
            at = at ?? (z => { }); int left = 0; string dst = Path.Combine(root, version), exe = Path.Combine(dst, Exe); if (!File.Exists(exe)) return -1;
            foreach (var d in Versions(root).Where(z => VerOf(z) < VerOf(dst)))
                try
                {
                    string old = Path.Combine(d, Exe); if (pointed(d) || !door && File.Exists(old) && Setup.InUse(old)) { left++; continue; }
                    Setup.KeepRecordings(d, dst); at("recordings");
                    Keep(Path.Combine(d, Settings), dst, "from-" + Path.GetFileName(d)); at("backup");
                    if (door)
                    {
                        File.WriteAllText(Path.Combine(d, Door), "AdeeboMeter.exe here only passes on to the installed version (an AI assistant was set up with this path).\r\n"); at("mark");
                        Mcp.LinkIn(d, exe, Exe); at("link");
                        if (!File.Exists(old) || new FileInfo(old).Length != new FileInfo(exe).Length) { left++; continue; }
                    }
                    foreach (var f in Directory.GetFiles(d).Where(z => { string n = Path.GetFileName(z); return !n.Equals(Exe, StringComparison.OrdinalIgnoreCase) && !(door && (n == Door || n.StartsWith("old-", StringComparison.Ordinal))); })) File.Delete(f);
                    foreach (var s in Directory.GetDirectories(d)) Directory.Delete(s, true);
                    at("emptied"); if (door) continue;
                    if (File.Exists(old)) File.Delete(old); at("gone"); Directory.Delete(d, true);   /* the program last: a folder cut off half-way is still known as ours */
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; left++; Program.Log("old version left for now: " + d + " (" + e.Message + ")"); }
            return left;
        }

        // why it failed, in words a person can act on
        internal static string Why(Exception e)
        {
            int c = e.HResult & 0xFFFF; bool win = (uint)e.HResult >> 16 == 0x8007;
            if (win && (c == 112 || c == 39)) return L.T("There isn't enough free space on the disk. Free about 50 MB and try again.");
            if (win && (c == 225 || c == 226)) return L.T("Your virus scanner removed the new program file. Look at what it says about AdeeboMeter, then try again.");
            if (e is UnauthorizedAccessException) return L.T("Windows didn't allow writing to the install folder. A security program or your IT team may block it.");
            return e.Message;
        }
    }
}
