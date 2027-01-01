// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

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
        // 26 Dec: about 1,570 small files, and Windows' virus scanner looks at each as it is opened - one after another an install sat on
        // "Copying Ask..." for a minute and a half. Four at once. False as soon as one says so; a file's error is thrown as it was
        static bool Each(List<KeyValuePair<string, string>> l, Func<KeyValuePair<string, string>, bool> one)
        {
            Exception bad = null;
            var r = Parallel.ForEach(l, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (z, st) => { try { if (!one(z)) st.Stop(); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; bad = e; st.Stop(); } });
            if (bad != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(bad).Throw(); return r.IsCompleted;
        }
        // every file of this version's page is in the folder, unchanged
        internal static bool Whole(string dir)
        {
            try { var l = Listed(); return l.Count > 0 && File.Exists(At(dir, l[0].Key)) && Each(l, z => Same(At(dir, z.Key), z.Value)); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("ask files: " + e.Message); return false; }
        }
        // an install: the page goes with the program. Written under another name first, so a cut-off copy is never opened
        internal static bool Copy(string from, string to) { return Copy(from, to, null); }
        internal static bool Copy(string from, string to, Action<float> step)
        {
            if (string.Equals(Path.GetFullPath(from), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase) || Whole(to)) return true;
            if (!Whole(from)) return false;
            string part = to + ".part"; if (Directory.Exists(part)) Directory.Delete(part, true);
            var l = Listed(); int n = 0; foreach (string d in l.Select(z => Path.GetDirectoryName(At(part, z.Key))).Distinct()) Directory.CreateDirectory(d);
            Each(l, z =>
            {
                string t = At(part, z.Key); File.Copy(At(from, z.Key), t, true); File.SetAttributes(t, FileAttributes.Normal); Setup.Unmark(t);   /* read-only files couldn't be removed later */
                int c = System.Threading.Interlocked.Increment(ref n); if (step != null && c % 100 == 0) step((float)c / l.Count); return true;
            });
            string old = to + ".old"; if (Directory.Exists(old)) Directory.Delete(old, true);
            if (Directory.Exists(to)) Directory.Move(to, old);   /* a file in use stops it here, with the folder still whole */
            Directory.Move(part, to);
            try { if (Directory.Exists(old)) Directory.Delete(old, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return true;
        }
        // the page's folder beside this program. winget starts it through a link in another folder: then it is beside the file the link names
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int GetFinalPathNameByHandle(SafeFileHandle f, StringBuilder path, int size, int flags);
        internal static string Beside(string exe)
        {
            try
            {
                if ((File.GetAttributes(exe) & FileAttributes.ReparsePoint) != 0)
                    using (var f = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        var b = new StringBuilder(1024); int n = GetFinalPathNameByHandle(f.SafeFileHandle, b, b.Capacity, 0);
                        if (n > 0 && n < b.Capacity) { string p = b.ToString(); if (p.StartsWith(@"\\?\", StringComparison.Ordinal) && !p.StartsWith(@"\\?\UNC", StringComparison.Ordinal)) exe = p.Substring(4); }
                    }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            return Path.Combine(Path.GetDirectoryName(exe), Dir);
        }
        // the copy earlier versions unpacked from the program (about 13 MB)
        internal static void DropUnpacked()
        {
            try { string old = Path.Combine(Program.DataDir, "ask-page"); if (Directory.Exists(old)) Directory.Delete(old, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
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
                    string here = Beside(System.Windows.Forms.Application.ExecutablePath); if (!Whole(here)) return null;
                    DropUnpacked(); return found = here;
                }
            }
        }
        // 1 Jan 2027: a new MindBot opens what the one before it kept (what you told Ask) in its own way. The first time, a copy of that is put
        // beside it first - one copy, gone after 14 days: and gone at once when you have Ask forget something: that mustn't live on in it
        internal static void DropKept(string data)
        {
            foreach (var d in new[] { data + "-before-update", data + "-before-update.part" }) try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("ask: the copy of what MindBot kept is still there: " + e.Message); }
        }
        internal static string Plain(string s) { return new string((s ?? "").Where(c => c >= 'a' && c <= 'z' || c == ' ').Take(20).ToArray()); }   /* a word from the page, for the log */
        internal static void KeepMemory(string data, string folder)
        {
            string keep = data + "-before-update", mark = Path.Combine(data, "mindbot.txt");
            try
            {
                string pin = ""; foreach (var l in File.ReadAllLines(Path.Combine(folder, "MINDBOT-PIN.txt"))) if (l.StartsWith("commit ", StringComparison.Ordinal)) pin = l.Substring(7).Trim();
                if (Directory.Exists(keep) && (DateTime.UtcNow - Directory.GetCreationTimeUtc(keep)).TotalDays > 14) Directory.Delete(keep, true);
                if (pin == "" || File.Exists(mark) && File.ReadAllText(mark).Trim() == pin) return;
                string db = Path.Combine(data, "EBWebView", "Default", "IndexedDB");
                if (Directory.Exists(db))
                {
                    string part = keep + ".part"; if (Directory.Exists(part)) Directory.Delete(part, true);
                    foreach (string f in Directory.GetFiles(db, "*", SearchOption.AllDirectories)) { string t = part + f.Substring(db.Length); Directory.CreateDirectory(Path.GetDirectoryName(t)); if (Path.GetFileName(f) != "LOCK") File.Copy(f, t, true); }
                    if (Directory.Exists(keep)) Directory.Delete(keep, true); if (Directory.Exists(part)) { Directory.Move(part, keep); Program.Log("ask: what MindBot kept was copied before its update"); }
                }
                Directory.CreateDirectory(data); File.WriteAllText(mark, pin);
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("ask: no copy of what MindBot kept: " + e.Message); }
        }
    }
}
