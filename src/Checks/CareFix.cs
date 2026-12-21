// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace AdeeboMeter
{
    // PC Care's quick fixes (Adeeb, 29 Nov: "PC maintenance and fixing, not only a network tool"). Each one is safe, needs no
    // admin, and is asked first on the page. What needs admin (sfc, DISM, a network reset) is shown there, never run here.
    static class CareFix
    {
        // ---------- temp files: only the user's own temp folder, only files untouched for a week, never through a link
        // Hunt5 (2 Dec): the scan remembers WHICH files it counted (a 64-bit key of path, size, written and created times - 8 bytes
        // a file, not the paths), and the clean-up deletes only those: nothing that was made, changed or grew after the count, and
        // never more files or bytes than the question said. Times are UTC, so a DST change can't move the week line.
        public sealed class TempScan { public int Files; public long Bytes; public bool Partial, Refused; public DateTime Cut; internal HashSet<long> Keys = new HashSet<long>(); }   /* Refused: the temp folder looks wrong (TempRootOk) - nothing counted, nothing deleted */   /* Partial: the count stopped at its time or item limit, so there are more (QA 29 Nov CORE-L5); Cut is UTC */
        static readonly TimeSpan TempAge = TimeSpan.FromDays(7);
        // review (blocker): TMP/TEMP can point anywhere (a script, a bad setting: C:\, the profile, Documents). Only the user's own
        // %LOCALAPPDATA%\Temp (or inside it), never the profile or above it, never in or above Documents, Desktop, OneDrive or
        // Windows. null = refused: PC Care counts nothing and deletes nothing.
        static string TempRoot()
        {
            try
            {
                string cand = Path.GetFullPath(Path.GetTempPath());
                /* review r3: short 8.3 names (ADEEBK~1) are read as their long names before any check, and a path with ".." is refused */
                cand = LongName(cand); if (cand.Replace('/', '\\').Split('\\').Any(p => p == "..")) { Program.Log("pc care: temp folder refused (..): " + cand); return null; }
                Func<Environment.SpecialFolder, string> sf = f => { try { return Environment.GetFolderPath(f); } catch (PlatformNotSupportedException) { return ""; } };
                Func<string, string, string> or = (a, b) => string.IsNullOrEmpty(a) ? (b ?? "") : a;   /* review r2: an empty folder lookup falls back to the environment */
                string prof = or(sf(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable("USERPROFILE")), win = or(sf(Environment.SpecialFolder.Windows), Environment.GetEnvironmentVariable("SystemRoot"));
                var keep = new List<string> { sf(Environment.SpecialFolder.MyDocuments), sf(Environment.SpecialFolder.DesktopDirectory), Environment.GetEnvironmentVariable("OneDrive"), Environment.GetEnvironmentVariable("OneDriveConsumer"), Environment.GetEnvironmentVariable("OneDriveCommercial"), prof == "" ? "" : Path.Combine(prof, "OneDrive"), sf(Environment.SpecialFolder.MyPictures), sf(Environment.SpecialFolder.MyMusic), sf(Environment.SpecialFolder.MyVideos), prof == "" ? "" : Path.Combine(prof, "Downloads") };   /* review r3: every personal folder, not only Documents and Desktop */
                if (!TempRootOk(cand, sf(Environment.SpecialFolder.LocalApplicationData), prof, win, keep.ToArray())) { Program.Log("pc care: temp folder refused: " + cand); return null; }
                /* review r2: a temp folder that is itself a link or junction could point at Documents - refused, nothing deleted through it */
                /* review r3: the temp folder and every folder above it - a link higher up could lead into Documents too */
                try { for (var d = new DirectoryInfo(cand); d != null; d = d.Parent) if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint) != 0) {   /* a refusal is safe: nothing is counted or deleted, the card says the folder looks wrong */ Program.Log("pc care: temp folder goes through a link, refused: " + d.FullName); return null; } }
                catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
                return cand.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            }
            catch (ArgumentException) { return null; } catch (System.Security.SecurityException) { return null; } catch (NotSupportedException) { return null; } catch (PathTooLongException) { return null; }
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern uint GetLongPathName(string shortPath, System.Text.StringBuilder longPath, uint size);
        static string LongName(string p)
        {
            if (p.IndexOf('~') < 0) return p;
            try { var sb = new System.Text.StringBuilder(1024); uint n = GetLongPathName(p, sb, (uint)sb.Capacity); return n > 0 && n < sb.Capacity ? sb.ToString() : p; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return p; }   /* not Windows: as it was */
        }
        // pure, for the self-test: paths compared without case, '/' read as '\', no trailing separator
        internal static bool TempRootOk(string cand, string localAppData, string profile, string windows, string[] personal)
        {
            Func<string, string> n = p => { var s = (p ?? "").Trim().Replace('/', '\\'); if (s.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) s = @"\\" + s.Substring(8); else if (s.StartsWith(@"\\?\", StringComparison.Ordinal) || s.StartsWith(@"\\.\", StringComparison.Ordinal)) s = s.Substring(4); return s.TrimEnd('\\'); };   /* review r2: \\?\ long-path names are read as the plain path */
            Func<string, string, bool> same = (a, b) => a != "" && b != "" && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            Func<string, string, bool> inside = (a, b) => a != "" && b != "" && (same(a, b) || a.StartsWith(b + "\\", StringComparison.OrdinalIgnoreCase));   /* a is b or under it */
            string c = n(cand), lad = n(localAppData), pr = n(profile), win = n(windows);
            if (c == "" || lad == "" || lad.StartsWith("\\\\", StringComparison.Ordinal)) return false;
            /* 1.1.8 spec: only the user's own %LOCALAPPDATA%\Temp, or a folder inside it (a Remote Desktop session's Temp\2). TMP or TEMP
               pointed anywhere else (C:\Temp, D:\tmp, a share) is refused: nothing counted, nothing deleted */
            if (!inside(c, lad + "\\Temp")) return false;
            if (inside(c, win) || same(c, pr) || inside(pr, c)) return false;
            foreach (var p in personal ?? new string[0]) { string q = n(p); if (inside(c, q) || inside(q, c)) return false; }
            return true;
        }
        // every old file under the temp folder - a folder that is a link or junction is never entered (it could point anywhere)
        // 19 Dec perf (PC test, Adeeb: "my temp folder could be like other people's"): a temp folder of 200,000 entries took
        // 8 s of processor to walk, 85% of it Windows listing folders. The basic listing (no short names, bigger batches) costs
        // about a third less; a FileInfo is made only for the old files. Where the call is missing (Mono) the walk below is used
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FindData { public uint Attr; public System.Runtime.InteropServices.ComTypes.FILETIME Made, Read, Wrote; public uint SizeHi, SizeLo, R0, R1; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Short; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileExW(string path, int infoLevel, out FindData data, int searchOp, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool FindNextFileW(IntPtr h, out FindData data);
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool FindClose(IntPtr h);
        static volatile bool noFastList;
        static DateTime Utc(System.Runtime.InteropServices.ComTypes.FILETIME t) { long v = ((long)(uint)t.dwHighDateTime << 32) | (uint)t.dwLowDateTime; if (v <= 0) return DateTime.MinValue; try { return DateTime.FromFileTimeUtc(v); } catch (ArgumentOutOfRangeException) { return DateTime.MaxValue; } }   /* 20 Dec: a date past year 9999 (a broken file) is "not old" - it threw and stopped PC Care */
        static IEnumerable<FileInfo> OldTemp(DateTime cutUtc, DateTime deadline, TempScan scan)
        {
            if (!noFastList && !Program.IsWine)
            {
                bool works = true;
                try { FindData probe; IntPtr h = FindFirstFileExW(Path.Combine(Environment.SystemDirectory, "*"), 1, out probe, 0, IntPtr.Zero, 2); if (h != new IntPtr(-1)) FindClose(h); }
                catch (Exception e) { if (!(e is DllNotFoundException || e is EntryPointNotFoundException)) throw; works = false; noFastList = true; }
                if (works) { foreach (var f in OldTempFast(cutUtc, deadline, scan)) yield return f; yield break; }
            }
            foreach (var f in OldTempSlow(cutUtc, deadline, scan)) yield return f;
        }
        internal static IEnumerable<FileInfo> OldTempFast(DateTime cutUtc, DateTime deadline, TempScan scan)
        {
            string root = TempRoot();
            if (root == null) { if (scan != null) scan.Refused = true; yield break; }
            root = root.TrimEnd('\\'); var stack = new List<string> { root }; int seen = 0;
            while (stack.Count > 0 && DateTime.UtcNow < deadline && seen < 200000)
            {
                string d = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1);
                var olds = new List<string>(); FindData fd;
                IntPtr h = FindFirstFileExW(d + "\\*", 1 /*FindExInfoBasic*/, out fd, 0, IntPtr.Zero, 2 /*FIND_FIRST_EX_LARGE_FETCH*/);
                if (h == new IntPtr(-1)) continue;   /* gone, no access, too long: skipped, like the walk below */
                try
                {
                    do
                    {
                        if (fd.Name == "." || fd.Name == ".." || string.IsNullOrEmpty(fd.Name)) continue;
                        seen++;
                        if ((fd.Attr & 0x400) != 0) continue;   /* FILE_ATTRIBUTE_REPARSE_POINT - a link: not followed, not deleted */
                        string full = d + "\\" + fd.Name;
                        if ((fd.Attr & 0x10) != 0) { stack.Add(full); continue; }   /* a folder */
                        if (Utc(fd.Wrote) < cutUtc && Utc(fd.Read) < cutUtc) olds.Add(full);
                    }
                    while (FindNextFileW(h, out fd));
                }
                finally { FindClose(h); }
                foreach (var o in olds) { FileInfo f; try { f = new FileInfo(o); } catch (Exception e) { if (!(e is IOException || e is ArgumentException || e is NotSupportedException || e is UnauthorizedAccessException || e is System.Security.SecurityException)) throw; continue; } yield return f; }   /* the folder is closed before its files are handed out (deleted) */
            }
            if (scan != null && stack.Count > 0) scan.Partial = true;
        }
        internal static IEnumerable<FileInfo> OldTempSlow(DateTime cutUtc, DateTime deadline, TempScan scan)
        {
            string root = TempRoot();
            if (root == null) { if (scan != null) scan.Refused = true; yield break; }
            var stack = new List<DirectoryInfo> { new DirectoryInfo(root) }; int seen = 0;
            while (stack.Count > 0 && DateTime.UtcNow < deadline && seen < 200000)
            {
                var d = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1);
                FileSystemInfo[] items;
                try { items = d.GetFileSystemInfos(); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; } catch (System.Security.SecurityException) { continue; }
                foreach (var it in items)
                {
                    seen++;
                    if ((it.Attributes & FileAttributes.ReparsePoint) != 0) continue;   /* a link: not followed, not deleted */
                    if (!it.FullName.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    var sub = it as DirectoryInfo; if (sub != null) { stack.Add(sub); continue; }
                    var f = it as FileInfo; if (f != null && f.LastWriteTimeUtc < cutUtc && f.LastAccessTimeUtc < cutUtc) yield return f;
                }
            }
            if (scan != null && stack.Count > 0) scan.Partial = true;   /* stopped with folders still to look in */
        }
        // the file as it was counted: its path (any case), size and times - a file changed or made again since has another key
        internal static long TempKey(FileInfo f)
        {
            ulong h = 14695981039346656037UL; string n = f.FullName.ToUpperInvariant();
            foreach (char c in n) { h ^= c; h *= 1099511628211UL; }
            foreach (long v in new[] { f.Length, f.LastWriteTimeUtc.Ticks, f.CreationTimeUtc.Ticks }) { h ^= (ulong)v; h *= 1099511628211UL; h ^= h >> 29; }
            return (long)h;
        }
        // 19 Dec (perf, PC test): PC care's check walked the temp folders twice in a row - its temp card and the Quick tidy card
        // each scanned (3.8 s of processor each on a full temp folder, 62% of the whole check). A scan is reused for 2 minutes;
        // deleting always counts again (CleanTemp), and only deletes files that match what was counted
        static readonly object scanLock = new object(); static TempScan lastScan; static DateTime lastScanAt; static string lastRoot;
        public static TempScan ScanTemp() { return ScanTemp(TimeSpan.FromMinutes(2)); }
        internal static TempScan ScanTemp(TimeSpan reuse)
        {
            lock (scanLock)
            {
                string root = TempRoot();   /* another temp folder (TEMP changed) is never answered from the old one's count */
                if (lastScan != null && !lastScan.Refused && reuse > TimeSpan.Zero && Clock.Age(lastScanAt) < reuse && string.Equals(root, lastRoot, StringComparison.OrdinalIgnoreCase)) return lastScan;
                var s = new TempScan(); var cut = DateTime.UtcNow - TempAge; s.Cut = cut;
                foreach (var f in OldTemp(cut, DateTime.UtcNow.AddSeconds(20), s)) { try { long k = TempKey(f); long len = f.Length; if (s.Keys.Add(k)) { s.Bytes += len; s.Files++; } } catch (IOException) { } }
                lastScan = s; lastScanAt = DateTime.Now; lastRoot = root; return s;
            }
        }
        internal static void ForgetScan() { lock (scanLock) lastScan = null; }
        // deletes what ScanTemp counted; a file in use is skipped (Windows won't let it go), then the folders this run emptied go
        // too (only those, never the temp folder itself). hunters17 LAB17-L2: never more than the count you confirmed.
        public static string CleanTemp() { return CleanTemp(null); }
        public static string CleanTemp(TempScan confirmed)
        {
            if (confirmed == null || confirmed.Keys == null) confirmed = ScanTemp(TimeSpan.Zero);
            ForgetScan();   /* what's left after a clean-up is counted again next time */
            if (confirmed.Refused || TempRoot() == null) return L.T("Your temp folder setting looks wrong - nothing was deleted.");
            var cut = confirmed.Cut; long freed = 0; int done = 0, kept = 0, ro = 0;
            var left = new HashSet<long>(confirmed.Keys); var emptied = new List<string>();
            foreach (var f in OldTemp(cut, DateTime.UtcNow.AddSeconds(60), null).ToList())
            {
                if (left.Count == 0 || done >= confirmed.Files) break;
                try
                {
                    long k = TempKey(f); if (!left.Contains(k)) continue;   /* not counted, or changed since the count */
                    long len = f.Length; if (freed + len > confirmed.Bytes) continue;
                    if ((f.Attributes & FileAttributes.ReadOnly) != 0) { ro++; left.Remove(k); continue; }   /* read-only: said so, not "in use" (QA 29 Nov CORE-ML7) */
                    string dn = f.DirectoryName; f.Delete(); left.Remove(k); freed += len; done++; if (dn != null) emptied.Add(dn);
                }
                catch (IOException) { kept++; } catch (UnauthorizedAccessException) { kept++; } catch (System.Security.SecurityException) { kept++; }
            }
            RemoveEmptied(emptied);
            Program.Log("pc care: temp cleanup freed " + freed + " bytes, " + done + " files, " + kept + " in use, " + ro + " read-only");
            return string.Format(L.T("Freed {0} · {1} files deleted"), Size(freed), done.ToString("N0", CultureInfo.CurrentCulture)) + (kept > 0 ? " · " + string.Format(L.T("{0} in use were left"), kept.ToString("N0", CultureInfo.CurrentCulture)) : "")
                 + (ro > 0 ? " · " + string.Format(L.T("{0} read-only were left"), ro.ToString("N0", CultureInfo.CurrentCulture)) : "");
        }
        // the folders a file was deleted from, deepest first; one that is now empty goes, and then its parent is looked at too -
        // never the temp folder itself, never a link, never a folder this run took nothing out of (an app's empty folder stays)
        internal static int RemoveEmptied(IEnumerable<string> dirs)
        {
            string root = TempRoot(); if (root == null) return 0; string rootNo = root.TrimEnd(Path.DirectorySeparatorChar); int gone = 0;
            var todo = new SortedSet<string>(Comparer<string>.Create((a, b) => a.Length != b.Length ? b.Length.CompareTo(a.Length) : string.Compare(a, b, StringComparison.OrdinalIgnoreCase)));
            foreach (var d in dirs) if (d != null) todo.Add(d.TrimEnd(Path.DirectorySeparatorChar));
            while (todo.Count > 0)
            {
                string d = todo.Min; todo.Remove(d);
                if (string.Equals(d, rootNo, StringComparison.OrdinalIgnoreCase) || !d.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0 || Directory.EnumerateFileSystemEntries(d).Any()) continue;
                    Directory.Delete(d, false); gone++;
                    var up = Path.GetDirectoryName(d); if (up != null) todo.Add(up.TrimEnd(Path.DirectorySeparatorChar));
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            return gone;
        }
        public static string Size(long b) { return b >= 1L << 30 || Math.Round(b / (double)(1L << 20)) >= 1024 ?   /* H2-36: 1023.6 MB is "1.0 GB" */ (b / (double)(1L << 30)).ToString("0.0", CultureInfo.CurrentCulture) + " GB" : b >= 1L << 20 ? (b / (double)(1L << 20)).ToString("0", CultureInfo.CurrentCulture) + " MB" : (b / 1024.0).ToString("0", CultureInfo.CurrentCulture) + " KB"; }   /* under 1 MB in KB, never "0 MB" (QA 29 Nov CORE-ML1) */

        // ---------- the DNS cache: Windows forgets the names it remembered and asks again (works without admin)
        [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")] static extern bool DnsFlush();
        public static string FlushDns()
        {
            try { if (DnsFlush()) { Program.Log("pc care: DNS cache flushed"); Ledger.FixDone("Flush DNS"); return L.T("Done - Windows looks names up fresh from now on."); } }
            catch (EntryPointNotFoundException) { } catch (DllNotFoundException) { }
            return L.T("Windows didn't do it - type ipconfig /flushdns in a Terminal.");
        }

        // ---------- Windows Explorer (the taskbar, Start, folder windows): ended and started again in this session only
        public static string RestartExplorer()
        {
            Ledger.FixDone("Restart Windows Explorer");   /* 20 Dec: tied to the open incident - what followed is said when it closes */
            int me = Process.GetCurrentProcess().SessionId; int ended = 0, refused = 0;
            /* 19 Dec (T69-1): only Windows' own explorer.exe is ended or counted as back - a same-named program is left alone */
            string shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            /* 19 Dec PC review: an explorer whose path can't be read (kind 2) may be the real one - never a second one started over it */
            Func<Process, int> kind = q => { try { return ExplorerKind(Native.ExePath(q.Id), shell); } catch (Exception e) { if (e is OutOfMemoryException) throw; return 2; } };
            bool unread = false;
            foreach (var p in Process.GetProcessesByName("explorer"))
                using (p)
                    try { if (p.SessionId != me) continue; int k = kind(p); if (k == 2) unread = true; if (k != 1) continue; p.Kill(); p.WaitForExit(4000); ended++; }
                    catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { refused++; }   /* 19 Dec (T47-4): a refused end is said, not taken for "wasn't running" */
            Thread.Sleep(1500);   /* Windows usually starts it again by itself */
            bool back = false;
            foreach (var p in Process.GetProcessesByName("explorer")) using (p) try { if (p.SessionId == me) { int k = kind(p); if (k == 1) back = true; if (k == 2) unread = true; } } catch (InvalidOperationException) { }
            if (ended == 0 && unread) refused++;   /* it couldn't be told apart, so it wasn't restarted - said like a refusal */
            bool started = false;
            if (!back && !unread)
                try { started = true; using (Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false })) { } }
                catch (System.ComponentModel.Win32Exception e) { Program.Log("pc care: explorer start: " + e.Message); return L.T("Explorer didn't come back - press Ctrl+Shift+Esc, then Run new task: explorer."); }
            Program.Log("pc care: explorer restarted (" + ended + ")");
            if (ended == 0 && refused > 0) return L.T("Windows didn't let Explorer be restarted from here - sign out and back in to refresh the taskbar.");
            return ended > 0 ? L.T("Done - the taskbar and Start came back fresh.") : started ? L.T("Explorer wasn't running - started it.") : L.T("Explorer is running - nothing needed restarting.");   /* LAB17-L4: Windows restarted it, not us */
        }

        // 1 Windows' own explorer.exe, 0 a same-named program elsewhere, 2 its path couldn't be read (another user's rights, a protected process)
        internal static int ExplorerKind(string path, string shell)
        {
            path = path ?? ""; if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path.Substring(4);
            if (path == "") return 2;
            return string.Equals(path, shell, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }

        // ---------- the Microsoft Store's cache (wsreset): the Store opens when it's done
        public static string ResetStore()
        {
            string ws = Path.Combine(Environment.SystemDirectory, "wsreset.exe");
            if (!File.Exists(ws)) return L.T("This Windows has no Store reset (wsreset) - nothing done.");
            try { using (Process.Start(new ProcessStartInfo(ws) { UseShellExecute = true })) { } Program.Log("pc care: store reset started"); return L.T("Started - the Store opens by itself when it's done."); }
            catch (System.ComponentModel.Win32Exception e) { Program.Log("pc care: wsreset: " + e.Message); return L.T("Windows didn't start it."); }
        }
    }
}
