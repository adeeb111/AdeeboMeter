// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.IO;
using System.Text;

namespace AdeeboMeter
{
    // ================================================================== small files, written whole or not at all (bug-hunt ML-2/ML-3/ML-4)
    // A hidden temp file in the same folder, renamed over the real name only once it's complete - a kill mid-write never
    // leaves half a certificate or key under its real name. Reads are capped so a huge file can't be pulled into memory.
    static class SafeFile
    {
        public const int Cap = 1 << 20;   /* 1 MB: far more than any certificate, key or recipient file */
        public static void WriteText(string path, string text) { WriteBytes(path, new UTF8Encoding(false).GetBytes(text)); }
        public static void WriteBytes(string path, byte[] data) { Write(path, f => f.Write(data, 0, data.Length), true); }
        public static void WriteParts(string path, Action<Stream> fill) { Write(path, fill, true); }   /* 22 Dec (memory): written piece by piece, never the whole file in memory */
        // like FileMode.CreateNew: an IOException if the name is already taken
        public static void WriteNew(string path, byte[] data) { Write(path, f => f.Write(data, 0, data.Length), false); }
        static void Write(string path, Action<Stream> fill, bool replace)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(path)), tmp = Path.Combine(dir, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part");
            try
            {
                using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write)) { fill(f); f.Flush(true); }
                if (replace && File.Exists(path)) File.Replace(tmp, path, null, true); else File.Move(tmp, path);
                tmp = null;
            }
            finally { if (tmp != null) try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        // Settings and points (review: a power cut right after a save could leave the file all zeros): the new copy is flushed
        // to the disk before it takes the real name, and the last good copy stays as <name>.bak for Pick to fall back on.
        // review r2: one save at a time per process, each with its own temp name - two saves at once never take each other's file
        static readonly object keepLock = new object();
        public static void WriteKeep(string path, string text) { WriteKeep(path, text, true); }
        // keepBak false: the file on disk now is known to be damaged (it couldn't be read) - it never becomes the .bak
        public static void WriteKeep(string path, string text, bool keepBak)
        {
            var data = new UTF8Encoding(false).GetBytes(text);
            lock (keepLock)
            {
                string tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                try
                {
                    using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { f.Write(data, 0, data.Length); f.Flush(true); }
                    if (!File.Exists(path)) { File.Move(tmp, path); tmp = null; return; }
                    bool keep = keepBak && !Bad(path);   /* a damaged file never replaces the good .bak (callers move an unreadable one aside first) */
                    try { File.Replace(tmp, path, keep ? path + ".bak" : null, true); tmp = null; return; }
                    catch (IOException) { } catch (PlatformNotSupportedException) { }
                    /* a scanner holding the file: the .bak is copied here and ReplaceFile moves the old file to a name of its own - it never touches .bak */
                    if (keep) try { File.Copy(path, path + ".bak", true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    Program.ReplaceFile(tmp, path); tmp = null;
                }
                finally { if (tmp != null) try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            }
        }
        // a damaged file moved aside as <name>.damaged (a copy left it in place, and the next save made it the .bak)
        public static void Aside(string path)
        {
            try { string d = path + ".damaged"; if (File.Exists(d)) File.Delete(d); File.Move(path, d); }
            catch (IOException e) { Program.Log(Path.GetFileName(path) + ": couldn't move the damaged file aside - " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log(Path.GetFileName(path) + ": couldn't move the damaged file aside - " + e.Message); }
        }
        // there and readable, but empty or all zero bytes (what a power cut mid-write leaves); a locked or missing file is not "bad"
        public static bool Bad(string path)
        {
            try
            {
                var fi = new FileInfo(path); if (!fi.Exists || fi.Length > Cap) return false;
                if (fi.Length == 0) return true;
                /* review r3: the first 4 KB tell - a power cut leaves the whole file zeros; no need to read all of it on every save */
                var buf = new byte[(int)Math.Min(4096, fi.Length)]; int got;
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) got = f.Read(buf, 0, buf.Length);
                for (int i = 0; i < got; i++) if (buf[i] != 0) return false;
                return true;
            }
            catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
        }
        // the file to read: the real one, or its .bak when the real one is there but empty or zeros and the .bak isn't
        // (a file deleted on purpose - a reset - is not brought back)
        public static string Pick(string path)
        {
            string bak = path + ".bak";
            if (Bad(path) && File.Exists(bak) && !Bad(bak)) { Program.Log(Path.GetFileName(path) + ": empty or damaged - reading the backup copy"); return bak; }
            return path;
        }
        // 2 Dec (Windows test): 1,500 random bytes with an '=' somewhere were read as good settings, every setting quietly went
        // back to default and the next save made the junk the .bak. A file is good only when its lines are mostly ones the reader
        // knows: at least one known line, and one for every three lines there. A line with a control character or a byte that
        // isn't UTF-8 never counts as known. One read of a file under 1 MB - cheap.
        public const int Missing = 0, Good = 1, Empty = 2, Damaged = 3, Locked = 4;
        public static int Judge(string path, Func<string, bool> lineOk, out string text)
        {
            text = null; byte[] data;
            try
            {
                var fi = new FileInfo(path); if (!fi.Exists) return Missing; if (fi.Length == 0) return Empty; if (fi.Length > Cap) return Damaged;
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                { data = new byte[f.Length]; int got = 0, n; while (got < data.Length && (n = f.Read(data, got, data.Length - got)) > 0) got += n; if (got < data.Length) Array.Resize(ref data, got); }
            }
            catch (IOException) { return Locked; } catch (UnauthorizedAccessException) { return Locked; }
            return JudgeBytes(data, lineOk, out text);
        }
        public static int JudgeBytes(byte[] data, Func<string, bool> lineOk, out string text)
        {
            text = new UTF8Encoding(false, false).GetString(data); if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);   /* a bad byte reads as U+FFFD */
            if (data.Length == 0) return Empty;
            int lines = 0, known = 0;
            foreach (var raw in text.Split('\n'))
            {
                string l = raw.TrimEnd('\r'); if (l.Trim() == "") continue; lines++;
                if (Clean(l) && lineOk(l)) known++;
            }
            return known > 0 && known * 3 >= lines ? Good : Damaged;
        }
        // no control character (a tab is fine), no DEL, no U+FFFD (what a byte that isn't UTF-8 reads as)
        public static bool Clean(string l) { foreach (char c in l) if ((c < ' ' && c != '\t') || c == '\x7f' || c == '\uFFFD') return false; return true; }
        // Settings and points: the text to read, or null when there's nothing usable (a first start, or damaged with no good backup).
        // A damaged file is moved aside as <name>.damaged; when the .bak is good its text is written back under the real name at
        // once (2 Dec: with only .bak and .damaged left, the next start took the missing file for a reset and began fresh, and the
        // save after that put the defaults into the .bak). keepBak: whether the next save may make the file on disk now the .bak.
        // A missing file is a reset - unless a .damaged one beside it says a recovery was cut short.
        public static string Load(string path, Func<string, bool> lineOk, out bool keepBak, out int state)
        {
            string text, bakText, bak = path + ".bak"; keepBak = true;
            state = Judge(path, lineOk, out text);
            if (state == Good) return text;
            if (state == Locked) { keepBak = false; return Judge(bak, lineOk, out bakText) == Good ? bakText : null; }   /* a scanner holding it is not damage: nothing moved, the .bak read if good (the caller decides) */
            if (state == Missing && !File.Exists(path + ".damaged")) return null;
            if (Judge(bak, lineOk, out bakText) == Good)
            {
                if (state == Damaged) Aside(path);
                try { WriteKeep(path, bakText, false); Program.Log(Path.GetFileName(path) + ": " + (state == Missing ? "missing after a damaged copy" : state == Empty ? "empty" : "damaged (moved aside as " + Path.GetFileName(path) + ".damaged)") + " - restored from the backup copy"); }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; keepBak = false; Program.Log(Path.GetFileName(path) + ": read from the backup copy, couldn't write it back - " + e.Message); }
                return bakText;
            }
            if (state == Damaged) { Aside(path); keepBak = false; Program.Log(Path.GetFileName(path) + ": damaged and no good backup - kept as " + Path.GetFileName(path) + ".damaged, starting from defaults"); }   /* even if moving it aside failed, the next save never makes it the .bak */
            else if (state == Empty) keepBak = false;
            return null;
        }
        public static string ReadText(string path, int cap = Cap)
        {
            var fi = new FileInfo(path); if (fi.Exists && fi.Length > cap) throw new IOException(fi.Name + " is over " + (cap >> 10) + " KB - far too big to be the file expected");
            return File.ReadAllText(path);
        }
    }
}
