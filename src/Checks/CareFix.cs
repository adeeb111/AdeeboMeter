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
        public sealed class TempScan { public int Files; public long Bytes; public bool Partial; public DateTime Cut; }   /* Partial: the count stopped at its time or item limit, so there are more (QA 29 Nov CORE-L5) */
        static readonly TimeSpan TempAge = TimeSpan.FromDays(7);
        // every old file under the temp folder - a folder that is a link or junction is never entered (it could point anywhere)
        static IEnumerable<FileInfo> OldTemp(DateTime cut, DateTime deadline) { return OldTemp(cut, deadline, null); }
        static IEnumerable<FileInfo> OldTemp(DateTime cut, DateTime deadline, TempScan scan)
        {
            string root = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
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
                    var f = it as FileInfo; if (f != null && f.LastWriteTime < cut && f.LastAccessTime < cut) yield return f;
                }
            }
            if (scan != null && stack.Count > 0) scan.Partial = true;   /* stopped with folders still to look in */
        }
        public static TempScan ScanTemp()
        {
            var s = new TempScan(); var cut = DateTime.Now - TempAge; s.Cut = cut;
            foreach (var f in OldTemp(cut, DateTime.UtcNow.AddSeconds(20), s)) { try { s.Bytes += f.Length; s.Files++; } catch (IOException) { } }
            return s;
        }
        // deletes what ScanTemp counts; a file in use is skipped (Windows won't let it go), then empty old folders go too
        // hunters17 LAB17-L2: with the count you confirmed, the same age line and at most that many files (a second, longer pass
        // found more than the dialog had said)
        public static string CleanTemp() { return CleanTemp(null); }
        public static string CleanTemp(TempScan confirmed)
        {
            var cut = confirmed != null && confirmed.Cut != DateTime.MinValue ? confirmed.Cut : DateTime.Now - TempAge; long freed = 0; int done = 0, kept = 0, ro = 0;
            int max = confirmed != null && !confirmed.Partial ? confirmed.Files : int.MaxValue; var emptied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in OldTemp(cut, DateTime.UtcNow.AddSeconds(60)).ToList())
            {
                if (done >= max) break;
                try { long len = f.Length; if ((f.Attributes & FileAttributes.ReadOnly) != 0) { ro++; continue; }   /* read-only: said so, not "in use" (QA 29 Nov CORE-ML7) */ string dn = f.DirectoryName; f.Delete(); freed += len; done++; if (dn != null) emptied.Add(dn); }
                catch (IOException) { kept++; } catch (UnauthorizedAccessException) { kept++; } catch (System.Security.SecurityException) { kept++; }
            }
            string root = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
            try
            {
                var dirs = new List<string>(); var stack = new List<string> { root };
                while (stack.Count > 0 && dirs.Count < 20000)
                {
                    string d = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1);
                    try { foreach (var s in Directory.GetDirectories(d)) { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue; dirs.Add(s); stack.Add(s); } }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                foreach (var d in dirs.OrderByDescending(z => z.Length))   /* deepest first */
                    try { if ((Directory.GetLastWriteTime(d) < cut || emptied.Contains(d)) && !Directory.EnumerateFileSystemEntries(d).Any()) { Directory.Delete(d, false); var up = Path.GetDirectoryName(d); if (up != null) emptied.Add(up); } }   /* LAB17-L3: a folder this run emptied counts as old (deleting its files made it look new) */
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            Program.Log("pc care: temp cleanup freed " + freed + " bytes, " + done + " files, " + kept + " in use, " + ro + " read-only");
            return string.Format(L.T("Freed {0} · {1} files deleted"), Size(freed), done.ToString("N0", CultureInfo.CurrentCulture)) + (kept > 0 ? " · " + string.Format(L.T("{0} in use were left"), kept.ToString("N0", CultureInfo.CurrentCulture)) : "")
                 + (ro > 0 ? " · " + string.Format(L.T("{0} read-only were left"), ro.ToString("N0", CultureInfo.CurrentCulture)) : "");
        }
        public static string Size(long b) { return b >= 1L << 30 ? (b / (double)(1L << 30)).ToString("0.0", CultureInfo.CurrentCulture) + " GB" : b >= 1L << 20 ? (b / (double)(1L << 20)).ToString("0", CultureInfo.CurrentCulture) + " MB" : (b / 1024.0).ToString("0", CultureInfo.CurrentCulture) + " KB"; }   /* under 1 MB in KB, never "0 MB" (QA 29 Nov CORE-ML1) */

        // ---------- the DNS cache: Windows forgets the names it remembered and asks again (works without admin)
        [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")] static extern bool DnsFlush();
        public static string FlushDns()
        {
            try { if (DnsFlush()) { Program.Log("pc care: DNS cache flushed"); return L.T("Done - Windows looks names up fresh from now on."); } }
            catch (EntryPointNotFoundException) { } catch (DllNotFoundException) { }
            return L.T("Windows didn't do it - type ipconfig /flushdns in a Terminal.");
        }

        // ---------- Windows Explorer (the taskbar, Start, folder windows): ended and started again in this session only
        public static string RestartExplorer()
        {
            int me = Process.GetCurrentProcess().SessionId; int ended = 0;
            foreach (var p in Process.GetProcessesByName("explorer"))
                using (p)
                    try { if (p.SessionId != me) continue; p.Kill(); p.WaitForExit(4000); ended++; }
                    catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            Thread.Sleep(1500);   /* Windows usually starts it again by itself */
            bool back = false;
            foreach (var p in Process.GetProcessesByName("explorer")) using (p) try { if (p.SessionId == me) back = true; } catch (InvalidOperationException) { }
            bool started = false;
            if (!back)
                try { started = true; using (Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false })) { } }
                catch (System.ComponentModel.Win32Exception e) { Program.Log("pc care: explorer start: " + e.Message); return L.T("Explorer didn't come back - press Ctrl+Shift+Esc, then Run new task: explorer."); }
            Program.Log("pc care: explorer restarted (" + ended + ")");
            return ended > 0 ? L.T("Done - the taskbar and Start came back fresh.") : started ? L.T("Explorer wasn't running - started it.") : L.T("Explorer is running - nothing needed restarting.");   /* LAB17-L4: Windows restarted it, not us */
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
