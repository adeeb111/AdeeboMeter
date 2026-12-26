// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace AdeeboMeter
{
    // 26 Dec 2026: the Ask page is an ordinary folder beside the program (ask\), no longer packed inside it and unpacked to the disk.
    // The program holds only the list of its files and their SHA-256 (tools/ask/pack.ps1): a folder that isn't exactly this
    // version's - changed, or one dropped beside a copy run from Downloads - is never opened, as the page can call the app
    static class AskFiles
    {
        internal const string Dir = "ask";
        internal static List<KeyValuePair<string, string>> Listed()
        {
            var l = new List<KeyValuePair<string, string>>();
            using (var rs = typeof(AskFiles).Assembly.GetManifestResourceStream("AdeeboMeter.ask.sum"))
            {
                if (rs == null) return l;
                using (var r = new StreamReader(rs)) for (string s; (s = r.ReadLine()) != null;) if (s.Length > 66) l.Add(new KeyValuePair<string, string>(s.Substring(66), s.Substring(0, 64)));
            }
            return l;
        }
        static string At(string dir, string name) { return Path.Combine(dir, name.Replace('/', Path.DirectorySeparatorChar)); }
        static bool Same(string file, string sum)
        {
            if (!File.Exists(file)) return false;
            using (var h = SHA256.Create()) using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) return string.Equals(BitConverter.ToString(h.ComputeHash(f)).Replace("-", ""), sum, StringComparison.OrdinalIgnoreCase);
        }
        // every file of this version's page is in the folder, unchanged
        internal static bool Whole(string dir)
        {
            try { var l = Listed(); return l.Count > 0 && l.All(z => Same(At(dir, z.Key), z.Value)); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("ask files: " + e.Message); return false; }
        }
        // an install: the page goes with the program. Written under another name first, so a cut-off copy is never opened
        internal static bool Copy(string from, string to)
        {
            if (string.Equals(Path.GetFullPath(from), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase) || Whole(to)) return true;
            if (!Whole(from)) return false;
            string part = to + ".part"; if (Directory.Exists(part)) Directory.Delete(part, true);
            foreach (var z in Listed()) { string t = At(part, z.Key); Directory.CreateDirectory(Path.GetDirectoryName(t)); File.Copy(At(from, z.Key), t, true); Setup.Unmark(t); }
            if (Directory.Exists(to)) Directory.Delete(to, true);
            Directory.Move(part, to); return true;
        }
        static readonly object k = new object(); static string found;
        // the folder to open, or null. Reads every file once a run - not on the window's thread
        internal static string Folder
        {
            get
            {
                lock (k)
                {
                    if (found != null) return found;
                    string here = Path.Combine(Program.Dir, Dir); if (!Whole(here)) return null;
                    /* the copy earlier versions unpacked from the program (about 13 MB) */
                    try { string old = Path.Combine(Program.DataDir, "ask-page"); if (Directory.Exists(old)) Directory.Delete(old, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    return found = here;
                }
            }
        }
    }
}
